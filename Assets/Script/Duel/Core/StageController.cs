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

        /// <summary>Thời gian tối thiểu màn Loading hiện trên màn hình để không bị chớp nháy.</summary>
        private const float MinLoadingSeconds = 1.2f;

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
        private float _lastAppliedAspect = -1f;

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

                // Màn Loading che toàn bộ quá trình dọn Menu và dựng đấu trường.
                await LoadingOverlay.ShowAsync();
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
                    await LoadingOverlay.HideAsync(0f);
                    return;
                }

                CurrentMapIndex = mapIndex;
                CurrentArenaResourceKey = arenaKey;
                _currentArenaInstance = Instantiate(prefab, Vector3.zero, Quaternion.identity);
                _currentArenaInstance.name = mapIndex == 2 ? "Arena_Map2" : "Arena_Map1";
                ResetMainCamera(); // ap dung lai offset camera cho arena vua tao

                // Chờ GameManager trong arena khởi động xong (1 khung hình) rồi mới gỡ màn Loading.
                await UniTask.Yield();
                await LoadingOverlay.HideAsync(MinLoadingSeconds);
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

                // Từ trận về Menu thì hiện màn Loading; từ StartScreen vào Menu thì không.
                if (stopArena) await LoadingOverlay.ShowAsync();

                if (UIManager.HasInstance)
                {
                    await UIManager.Instance.HideAllModalsAsync(false);
                    await UIManager.Instance.HideAllActivitiesAsync(false);
                    await UIManager.Instance.HideAllScreensAsync(false);
                }

                if (stopArena)
                {
                    // Rời trận PVP Online (nếu có): ngắt phòng để đối thủ biết và không còn gói tin gửi vào arena đã hủy.
                    if (OnlineMatchService.HasInstance)
                    {
                        OnlineMatchService.Instance.LeaveRoomAndReset();
                    }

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

                if (stopArena)
                {
                    await UniTask.Yield();
                    await LoadingOverlay.HideAsync(MinLoadingSeconds);
                }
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

        private void LateUpdate()
        {
            Camera cam = mainCamera != null ? mainCamera : Camera.main;
            if (cam != null && cam.orthographic && !Mathf.Approximately(cam.aspect, _lastAppliedAspect))
            {
                ApplyResponsiveOrthoSize(cam);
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
            cam.backgroundColor = Color.black;
            ApplyResponsiveOrthoSize(cam);
        }

        private void ApplyResponsiveOrthoSize(Camera cam)
        {
            if (cam == null || cam.aspect <= 0.01f) return;
            _lastAppliedAspect = cam.aspect;
            const float referenceAspect = 16f / 9f;
            const float referenceOrthoSize = 5f;
            // Man hinh dien thoai dai (19:9, 20:9, 21:9) rong hon map 16:9 (17.78 don vi),
            // nen co orthoSize theo ti le ngang de dau truong phu tran vien khong bi vien den 2 ben.
            cam.orthographicSize = cam.aspect > referenceAspect
                ? referenceOrthoSize * (referenceAspect / cam.aspect)
                : referenceOrthoSize;

            // Khi co orthoSize, canh duoi cua khung nhin bi keo len -> platform tut xuong sat day man hinh
            // va bi cac nut dieu khien che mat. Dich camera xuong de canh duoi van o -referenceOrthoSize
            // (nhu man 16:9), platform nho do se nam cao hon tren man hinh.
            // Chi ap dung khi dang co arena; o Lobby giu camera o goc toa do.
            float yOffset = _currentArenaInstance != null
                ? cam.orthographicSize - referenceOrthoSize
                : 0f;
            Vector3 camPos = cam.transform.position;
            camPos.y = yOffset;
            cam.transform.position = camPos;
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
