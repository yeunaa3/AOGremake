using System.Collections.Generic;
using AOG.Core.Assets;
using AOG.Core.PubSub;
using UnityEngine;
using ZBase.Foundation.PubSub;

namespace AOG.Duel
{
    /// <summary>
    /// Sân khấu tách biệt đặt ở ngoài vùng nhìn Camera chính để quay riêng con Nhân vật 2D
    /// bằng một Camera phụ trong suốt đổ vào RenderTexture cho RawImage trên MenuScreen / LoadoutScreen.
    /// </summary>
    public sealed class LobbyCharacterStage : MonoBehaviour
    {
        public const string ResourceKey = "Gameplay/LobbyCharacterStage";
        private static readonly Vector3 DefaultStageWorldPos = new Vector3(120f, 0f, 0f);

        private static LobbyCharacterStage _instance;
        public static LobbyCharacterStage Instance => _instance;
        public static bool HasInstance => _instance != null;

        [Header("Tham chiếu Sân khấu & Camera")]
        [SerializeField] private Camera previewCamera;
        [SerializeField] private Gear characterGear;
        [SerializeField] private int textureResolution = 720;
        [SerializeField] private float previewOrthoSize = 3.2f;

        private RenderTexture _renderTexture;
        private readonly List<ISubscription> _subscriptions = new();

        public RenderTexture PreviewTexture
        {
            get
            {
                EnsureRenderTexture();
                return _renderTexture;
            }
        }

        public static RenderTexture GetOrCreatePreviewTexture()
        {
            LobbyCharacterStage stage = EnsureStage();
            return stage != null ? stage.PreviewTexture : null;
        }

        public static LobbyCharacterStage EnsureStage()
        {
            if (_instance != null) return _instance;

            _instance = FindFirstObjectByType<LobbyCharacterStage>(FindObjectsInactive.Include);
            if (_instance != null)
            {
                _instance.InitializeStage();
                return _instance;
            }

            GameObject prefab = AssetLoader.LoadPrefab(ResourceKey);
            if (prefab != null)
            {
                GameObject go = Instantiate(prefab, DefaultStageWorldPos, Quaternion.identity);
                go.name = "LobbyCharacterStage";
                _instance = go.GetComponent<LobbyCharacterStage>();
            }

            if (_instance == null)
            {
                GameObject fallback = new GameObject("LobbyCharacterStage");
                fallback.transform.position = DefaultStageWorldPos;
                _instance = fallback.AddComponent<LobbyCharacterStage>();
            }

            _instance.InitializeStage();
            return _instance;
        }

        public static void SetStageActive(bool active)
        {
            if (active)
            {
                LobbyCharacterStage stage = EnsureStage();
                if (stage != null)
                {
                    if (!stage.gameObject.activeSelf) stage.gameObject.SetActive(true);
                    stage.RefreshAppearance();
                }
            }
            else if (_instance != null && _instance.gameObject.activeSelf)
            {
                _instance.gameObject.SetActive(false);
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            InitializeStage();
        }

        private void OnEnable()
        {
            SubscribeEvents();
            RefreshAppearance();
        }

        private void OnDisable()
        {
            ClearSubscriptions();
        }

        private void OnDestroy()
        {
            ClearSubscriptions();
            if (previewCamera != null && previewCamera.targetTexture == _renderTexture)
            {
                previewCamera.targetTexture = null;
            }
            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
                _renderTexture = null;
            }
            if (_instance == this) _instance = null;
        }

        private void InitializeStage()
        {
            EnsureCameraAndCharacter();
            EnsureRenderTexture();
            RefreshAppearance();
        }

        private void EnsureCameraAndCharacter()
        {
            if (previewCamera == null)
            {
                previewCamera = GetComponentInChildren<Camera>(true);
                if (previewCamera == null)
                {
                    GameObject camGo = new GameObject("PreviewCamera");
                    camGo.transform.SetParent(transform, false);
                    camGo.transform.localPosition = new Vector3(0f, 0f, -10f);
                    previewCamera = camGo.AddComponent<Camera>();
                }
            }

            previewCamera.orthographic = true;
            previewCamera.orthographicSize = previewOrthoSize;
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            previewCamera.depth = -5f;
            previewCamera.useOcclusionCulling = false;

            if (characterGear == null)
            {
                characterGear = GetComponentInChildren<Gear>(true);
            }

            if (characterGear != null)
            {
                Rigidbody2D rb = characterGear.GetComponent<Rigidbody2D>();
                if (rb != null)
                {
                    rb.bodyType = RigidbodyType2D.Kinematic;
                    rb.simulated = false;
                }
                AutoShoot shoot = characterGear.GetComponent<AutoShoot>();
                if (shoot != null) shoot.enabled = false;
                PlayerMove move = characterGear.GetComponent<PlayerMove>();
                if (move != null) move.enabled = false;
                PlayerAction action = characterGear.GetComponent<PlayerAction>();
                if (action != null) action.enabled = false;
                KeyInput keyIn = characterGear.GetComponent<KeyInput>();
                if (keyIn != null) keyIn.enabled = false;
                TouchInput touchIn = characterGear.GetComponent<TouchInput>();
                if (touchIn != null) touchIn.enabled = false;
                Bot bot = characterGear.GetComponent<Bot>();
                if (bot != null) bot.enabled = false;
            }
        }

        private void EnsureRenderTexture()
        {
            int res = Mathf.Clamp(textureResolution, 256, 1024);
            if (_renderTexture == null)
            {
                _renderTexture = new RenderTexture(res, res, 16, RenderTextureFormat.ARGB32)
                {
                    name = "LobbyCharacterPreviewRT",
                    filterMode = FilterMode.Bilinear,
                    useMipMap = false,
                    autoGenerateMips = false
                };
                _renderTexture.Create();
            }

            if (previewCamera != null && previewCamera.targetTexture != _renderTexture)
            {
                previewCamera.targetTexture = _renderTexture;
            }
        }

        public void RefreshAppearance()
        {
            if (characterGear == null) return;

            PlayerLoadoutManager loadoutMgr = PlayerLoadoutManager.Instance;
            if (loadoutMgr != null && loadoutMgr.EquippedBow != null)
            {
                characterGear.EquipBow(loadoutMgr.EquippedBow);
            }

            if (CharacterSkinManager.Instance != null)
            {
                CharacterSkinManager.Instance.ApplyCurrentSkin(characterGear.gameObject);
            }
        }

        private void SubscribeEvents()
        {
            ClearSubscriptions();
            var sub = WorldMessenger.Subscriber.Scope<LoadoutScope>();
            _subscriptions.Add(sub.Subscribe<BowChangedMessage>(msg =>
            {
                if (characterGear != null && msg.Bow != null) characterGear.EquipBow(msg.Bow);
            }));
            _subscriptions.Add(sub.Subscribe<ActiveSkillSetChangedMessage>((ActiveSkillSetChangedMessage _) => RefreshAppearance()));
            _subscriptions.Add(sub.Subscribe<SkinChangedMessage>((SkinChangedMessage _) => RefreshAppearance()));
        }

        private void ClearSubscriptions()
        {
            for (int i = 0; i < _subscriptions.Count; i++) _subscriptions[i]?.Dispose();
            _subscriptions.Clear();
        }
    }
}
