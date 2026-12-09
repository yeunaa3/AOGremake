using System;
using AOG.Core.Assets;
using AOG.Core.Pool;
using AOG.Core.PubSub;
using AOG.Core.UI;
using Cysharp.Threading.Tasks;
using UnityEngine;
using ZBase.Foundation.PubSub;

namespace AOG.Duel
{
    /// <summary>
    /// Bộ điều phối trung tâm trong Scene duy nhất (Main.unity, kiến trúc 1-Scene chuẩn Eatventure):
    /// Chuyển đổi mượt mà giữa StartScreen -> MenuScreen/LoadoutScreen -> Arena_Map1/Arena_Map2 Prefab mà không cần SceneManager.LoadScene.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class StageController : MonoBehaviour
    {
        public const string ArenaMap1Key = "Gameplay/Arena_Map1";
        public const string ArenaMap2Key = "Gameplay/Arena_Map2";

        private static StageController _singleton;
        private static bool _isQuitting;

        public static StageController Instance => _singleton;
        public static bool HasInstance => _singleton != null && !_isQuitting;

        [Header("Khởi Động")]
        [SerializeField] private bool showStartScreenOnBoot = true;
        [SerializeField] private Camera mainCamera;

        [Header("Nhạc Nền Menu (Lobby)")]
        [SerializeField] private AudioClip angelLobbyBgm;
        [SerializeField, Range(0f, 1f)] private float angelLobbyVolume = 0.5f;
        [SerializeField] private AudioClip devilLobbyBgm;
        [SerializeField, Range(0f, 1f)] private float devilLobbyVolume = 0.5f;

        private GameObject _currentArenaInstance;
        private bool _isTransitioning;
        private bool _suppressAutoBoot;

        public int CurrentMapIndex { get; private set; }
        public string CurrentArenaResourceKey { get; private set; } = string.Empty;
        public bool IsInMatch => _currentArenaInstance != null;

        public static StageController EnsureRuntimeInstance(bool bootStartScreen = false)
        {
            if (HasInstance) return _singleton;

            StageController found = FindFirstObjectByType<StageController>();
            if (found != null)
            {
                _singleton = found;
                return found;
            }

            GameObject go = new GameObject("StageController");
            StageController ctrl = go.AddComponent<StageController>();
            ctrl._suppressAutoBoot = !bootStartScreen;
            ctrl.showStartScreenOnBoot = bootStartScreen;
            return ctrl;
        }

        private void Awake()
        {
            if (_singleton != null && _singleton != this)
            {
                Destroy(gameObject);
                return;
            }
            _singleton = this;
            _isQuitting = false;

            if (mainCamera == null) mainCamera = Camera.main;
            ResetMainCamera();
        }

        private void OnDestroy()
        {
            if (_singleton == this) _singleton = null;
        }

        private void OnApplicationQuit() => _isQuitting = true;

        private void Start()
        {
            SetupMenuMusic();
            if (_suppressAutoBoot) return;

            if (showStartScreenOnBoot)
            {
                BootStartScreenAsync().Forget();
            }
            else
            {
                OpenMenuFromStart();
            }
        }

        private async UniTaskVoid BootStartScreenAsync()
        {
            LobbyCharacterStage.SetStageActive(false);
            if (UIManager.Instance != null)
            {
                await UIManager.Instance.HideAllScreensAsync(false);
            }

            WorldMessenger.Publisher.Scope<UIScope>().Publish(
                new ShowScreenMessage(StartScreen.ResourceKey, null, playAnimation: false, loadAsync: false),
                logger: WorldMessenger.QuietLogger);
        }

        public void OpenMenuFromStart()
        {
            OpenMenuAsync(stopArena: false).Forget();
        }

        public void ReturnToMenu()
        {
            OpenMenuAsync(stopArena: true).Forget();
        }

        public void EnterMatch(string mapNameOrResourceKey)
        {
            (string arenaKey, int mapIdx) = ResolveArenaTarget(mapNameOrResourceKey);
            LoadArenaAsync(arenaKey, mapIdx).Forget();
        }

        public void ReloadCurrentArena()
        {
            string key = !string.IsNullOrEmpty(CurrentArenaResourceKey) ? CurrentArenaResourceKey : ArenaMap1Key;
            int mapIdx = CurrentMapIndex == 2 ? 2 : 1;
            LoadArenaAsync(key, mapIdx).Forget();
        }

        private static (string key, int mapIndex) ResolveArenaTarget(string mapNameOrKey)
        {
            if (!string.IsNullOrEmpty(mapNameOrKey) &&
                (mapNameOrKey.IndexOf("Map2", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 mapNameOrKey.IndexOf("Devil", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 mapNameOrKey.IndexOf("Hell", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return (ArenaMap2Key, 2);
            }
            return (ArenaMap1Key, 1);
        }

        private async UniTaskVoid LoadArenaAsync(string arenaKey, int mapIndex)
        {
            if (_isTransitioning) return;
            _isTransitioning = true;
            try
            {
                Time.timeScale = 1f;
                LobbyCharacterStage.SetStageActive(false);

                if (UIManager.HasInstance)
                {
                    await UIManager.Instance.HideAllModalsAsync(false);
                    await UIManager.Instance.HideAllActivitiesAsync(false);
                    await UIManager.Instance.HideAllScreensAsync(false);
                }

                UnloadCurrentArenaInternal();
                await UniTask.Yield();

                ResetMainCamera();

                GameObject prefab = AssetLoader.LoadPrefab(arenaKey);
                if (prefab == null)
                {
                    Debug.LogError($"[StageController] Không tìm thấy prefab đấu trường '{arenaKey}' trong Resources/!");
                    LobbyCharacterStage.SetStageActive(true);
                    return;
                }

                CurrentMapIndex = mapIndex;
                CurrentArenaResourceKey = arenaKey;
                _currentArenaInstance = Instantiate(prefab, Vector3.zero, Quaternion.identity);
                _currentArenaInstance.name = mapIndex == 2 ? "Arena_Map2" : "Arena_Map1";
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        private async UniTaskVoid OpenMenuAsync(bool stopArena)
        {
            if (_isTransitioning) return;
            _isTransitioning = true;
            try
            {
                Time.timeScale = 1f;

                if (UIManager.HasInstance)
                {
                    await UIManager.Instance.HideAllModalsAsync(false);
                    await UIManager.Instance.HideAllActivitiesAsync(false);
                    await UIManager.Instance.HideAllScreensAsync(false);
                }

                if (stopArena)
                {
                    UnloadCurrentArenaInternal();
                    await UniTask.Yield();
                }

                CurrentMapIndex = 0;
                CurrentArenaResourceKey = string.Empty;
                ResetMainCamera();

                LobbyCharacterStage.SetStageActive(true);
                SetupMenuMusic();
                MenuMusicManager.Instance?.PlayLobbyMusic();

                WorldMessenger.Publisher.Scope<UIScope>().Publish(
                    new ShowScreenMessage(MenuScreen.ResourceKey, null, playAnimation: false, loadAsync: false),
                    logger: WorldMessenger.QuietLogger);
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        private void UnloadCurrentArenaInternal()
        {
            if (PoolManager.HasInstance)
            {
                PoolManager.Instance.ReturnAll();
            }

            if (_currentArenaInstance != null)
            {
                Destroy(_currentArenaInstance);
                _currentArenaInstance = null;
            }

            if (PoolManager.HasInstance)
            {
                PoolManager.Instance.CleanupAfterArenaUnload();
            }
        }

        private void ResetMainCamera()
        {
            Camera cam = mainCamera != null ? mainCamera : Camera.main;
            if (cam == null) return;
            mainCamera = cam;
            cam.transform.position = new Vector3(0f, 0f, -10f);
            cam.transform.rotation = Quaternion.identity;
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.backgroundColor = Color.black;
        }

        private void SetupMenuMusic()
        {
            if (MenuMusicManager.HasInstance) return;
#if UNITY_EDITOR
            if (angelLobbyBgm == null)
                angelLobbyBgm = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/BGM_Lobby_Angel.ogg");
            if (devilLobbyBgm == null)
                devilLobbyBgm = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/BGM_Lobby_Devil.ogg");
#endif
            MenuMusicManager.EnsureInstance(angelLobbyBgm, devilLobbyBgm, angelLobbyVolume, devilLobbyVolume);
        }
    }
}
