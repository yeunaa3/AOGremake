using System;
using System.Collections.Generic;
using AOG.Core.Assets;
using AOG.Core.PubSub;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ZBase.Foundation.PubSub;
using ZBase.UnityScreenNavigator.Core;
using ZBase.UnityScreenNavigator.Core.Activities;
using ZBase.UnityScreenNavigator.Core.Modals;
using ZBase.UnityScreenNavigator.Core.Screens;
using ZBase.UnityScreenNavigator.Core.Windows;

namespace AOG.Core.UI
{
    /// <summary>
    /// Quản lý giao diện tập trung bằng ZBase.UnityScreenNavigator + ZBase.Foundation.PubSub (tương tự Eatventure).
    /// Tự tạo ScreenContainer, ModalContainer, ActivityContainer và xử lý Show/Hide qua UIScope.
    /// </summary>
    [DefaultExecutionOrder(-110)]
    public sealed class UIManager : MonoBehaviour, IModalContainerCallbackReceiver
    {
        public const string NavigatorSettingsResourcePath = "UI/UnityScreenNavigatorSettings";
        public const string ContainerSettingsResourcePath = "UI/WindowContainerSettings";

        private static UIManager _singleton;
        private static bool _isQuitting;

        /// <summary>Cổng truy cập duy nhất tới UIManager toàn game.</summary>
        public static UIManager Instance
        {
            get
            {
                if (_isQuitting) return null;
                if (_singleton == null)
                {
                    _singleton = FindFirstObjectByType<UIManager>();
                    if (_singleton == null)
                    {
                        var go = new GameObject("[Core] UIManager");
                        _singleton = go.AddComponent<UIManager>();
                    }
                    DontDestroyOnLoad(_singleton.gameObject);
                }
                return _singleton;
            }
        }

        public static bool HasInstance => _singleton != null && !_isQuitting;

        public ScreenContainer ScreenContainer => _screenContainer;
        public ModalContainer ModalContainer => _modalContainer;
        public ActivityContainer ActivityContainer => _activityContainer;

        /// <summary>Trả về true nếu đang có Modal mở hoặc đang chạy transition đóng/mở.</summary>
        public bool IsAnyModalOpen =>
            _modalContainer != null && (_modalContainer.Modals.Count > 0 || _modalContainer.IsInTransition);

        /// <summary>Trả về true ngay tại frame mà Modal vừa đóng xong.</summary>
        public bool WasClosedThisFrame => _lastClosedFrame == Time.frameCount;

        private readonly List<ISubscription> _subscriptions = new();

        private UnityScreenNavigatorSettings _settings;
        private WindowContainerManager _containerManager;
        private ScreenContainer _screenContainer;
        private ModalContainer _modalContainer;
        private ActivityContainer _activityContainer;

        private bool _isTransitioning;
        private bool _isHidingActivities;
        private int _lastClosedFrame = -1;

        /// <summary>
        /// Tìm Transform gốc chứa HUD trận đấu đang bật (ưu tiên Screen hiện tại trong UIManager, dự phòng Scene Canvas).
        /// </summary>
        public static Transform FindActiveHudRoot()
        {
            if (HasInstance && _singleton._screenContainer != null &&
                _singleton._screenContainer.Screens.Count > 0 &&
                _singleton._screenContainer.Current.View != null)
            {
                return _singleton._screenContainer.Current.View.transform;
            }

            Canvas sceneCanvas = FindSceneCanvas();
            return sceneCanvas != null ? sceneCanvas.transform : null;
        }

        /// <summary>
        /// Tìm Canvas chính thuộc Scene hiện tại, bỏ qua toàn bộ Canvas thuộc hệ thống UIManager.
        /// </summary>
        public static Canvas FindSceneCanvas()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            Canvas fallback = null;
            for (int i = 0; i < canvases.Length; i++)
            {
                Canvas c = canvases[i];
                if (c == null) continue;
                if (HasInstance && c.transform.IsChildOf(_singleton.transform)) continue;

                if (c.gameObject.scene == activeScene)
                {
                    if (c.transform.parent == null) return c;
                    if (fallback == null) fallback = c;
                }
                else if (fallback == null)
                {
                    fallback = c;
                }
            }

            return fallback;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitialize()
        {
            _ = Instance;
        }

        private void Awake()
        {
            if (_singleton != null && _singleton != this)
            {
                Destroy(gameObject);
                return;
            }

            _singleton = this;
            DontDestroyOnLoad(gameObject);

            SetupNavigatorContainers();
            SubscribeEvents();
            EnsureEventSystem();

            SceneManager.sceneLoaded += HandleSceneLoaded;
            SceneManager.sceneUnloaded += HandleSceneUnloaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneUnloaded -= HandleSceneUnloaded;

            if (_modalContainer != null)
            {
                _modalContainer.RemoveCallbackReceiver(this);
            }

            for (int i = 0; i < _subscriptions.Count; i++)
            {
                _subscriptions[i]?.Dispose();
            }
            _subscriptions.Clear();

            if (_singleton == this) _singleton = null;
        }

        private void OnApplicationQuit() => _isQuitting = true;

        private void Update()
        {
            if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
            if (!IsAnyModalOpen) return;

            WorldMessenger.Publisher.Scope<UIScope>()
                .Publish(new BackKeyMessage(), logger: WorldMessenger.QuietLogger);
        }

        /// <summary>Mở Modal trực tiếp bằng UniTask (khuyến khích gọi qua PubSub UIScope).</summary>
        public UniTask ShowModalAsync(string resourcePath, object data = null, bool playAnimation = true, bool loadAsync = false)
        {
            return HandleShowModalAsync(new ShowModalMessage(resourcePath, data, playAnimation, loadAsync));
        }

        /// <summary>Đóng tất cả Modal đang mở (thường dùng trước khi chuyển Scene).</summary>
        public async UniTask HideAllModalsAsync(bool playAnimation = false)
        {
            if (_modalContainer == null || _modalContainer.Modals.Count == 0) return;

            if (_modalContainer.IsInTransition)
            {
                await UniTask.WaitUntil(() => _modalContainer == null || !_modalContainer.IsInTransition);
                if (_modalContainer == null || _modalContainer.Modals.Count == 0) return;
            }

            _isTransitioning = true;
            try
            {
                while (_modalContainer != null && _modalContainer.Modals.Count > 0)
                {
                    _lastClosedFrame = Time.frameCount;
                    await _modalContainer.PopAsync(playAnimation);
                }
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        /// <summary>Đóng tất cả Screen đang mở trong ScreenContainer.</summary>
        public async UniTask HideAllScreensAsync(bool playAnimation = false)
        {
            if (_screenContainer == null || _screenContainer.Screens.Count == 0) return;

            if (_screenContainer.IsInTransition)
            {
                await UniTask.WaitUntil(() => _screenContainer == null || !_screenContainer.IsInTransition);
                if (_screenContainer == null || _screenContainer.Screens.Count == 0) return;
            }

            while (_screenContainer != null && _screenContainer.Screens.Count > 0)
            {
                await _screenContainer.PopAsync(playAnimation);
            }
        }

        /// <summary>Đóng tất cả Activity đang mở (ví dụ Tutorial) trước khi chuyển Scene.</summary>
        public async UniTask HideAllActivitiesAsync(bool playAnimation = false)
        {
            if (_activityContainer == null || _activityContainer.Activities.Count == 0 || _isHidingActivities) return;

            _isHidingActivities = true;
            try
            {
                await _activityContainer.HideAllAsync(playAnimation);
            }
            finally
            {
                _isHidingActivities = false;
            }
        }

        #region IModalContainerCallbackReceiver

        public void BeforePush(Modal enterModal, Modal exitModal, Memory<object> args)
        {
            if (_modalContainer != null && _modalContainer.Modals.Count == 0)
            {
                WorldMessenger.Publisher.Scope<UIScope>()
                    .Publish(new ModalVisibilityChangedMessage(true), logger: WorldMessenger.QuietLogger);
            }
        }

        public void AfterPush(Modal enterModal, Modal exitModal, Memory<object> args)
        {
        }

        public void BeforePop(Modal enterModal, Modal exitModal, Memory<object> args)
        {
            _lastClosedFrame = Time.frameCount;
        }

        public void AfterPop(Modal enterModal, Modal exitModal, Memory<object> args)
        {
            _lastClosedFrame = Time.frameCount;
            if (_modalContainer != null && _modalContainer.Modals.Count == 0)
            {
                WorldMessenger.Publisher.Scope<UIScope>()
                    .Publish(new ModalVisibilityChangedMessage(false), logger: WorldMessenger.QuietLogger);
            }
        }

        #endregion

        #region Private Setup & PubSub Handlers

        private void SetupNavigatorContainers()
        {
            _settings = AssetLoader.Load<UnityScreenNavigatorSettings>(NavigatorSettingsResourcePath);
            if (_settings == null)
            {
                _settings = ScriptableObject.CreateInstance<UnityScreenNavigatorSettings>();
            }
            UnityScreenNavigatorSettings.DefaultSettings = _settings;
            _settings.Initialize();

            var rootGo = new GameObject("NavigatorRootCanvas", typeof(RectTransform));
            rootGo.transform.SetParent(transform, false);

            var canvas = rootGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            var scaler = rootGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            rootGo.AddComponent<GraphicRaycaster>();
            _containerManager = rootGo.AddComponent<WindowContainerManager>();

            WindowContainerSettings containerSettings = AssetLoader.Load<WindowContainerSettings>(ContainerSettingsResourcePath);
            if (containerSettings != null && containerSettings.Containers.Length > 0)
            {
                CreateContainersFromConfigs(containerSettings.Containers.Span);
            }
            else
            {
                WindowContainerConfig[] fallbackConfigs =
                {
                    new() { name = "Screens", containerType = WindowContainerType.Screen, overrideSorting = true, orderInLayer = 0 },
                    new() { name = "Modals", containerType = WindowContainerType.Modal, overrideSorting = true, orderInLayer = 100 },
                    new() { name = "Activities", containerType = WindowContainerType.Activity, overrideSorting = true, orderInLayer = 200 }
                };
                CreateContainersFromConfigs(fallbackConfigs);
            }

            if (_modalContainer != null)
            {
                _modalContainer.AddCallbackReceiver(this);
            }
        }

        private void CreateContainersFromConfigs(ReadOnlySpan<WindowContainerConfig> configs)
        {
            for (int i = 0; i < configs.Length; i++)
            {
                WindowContainerConfig config = configs[i];
                switch (config.containerType)
                {
                    case WindowContainerType.Screen:
                        _screenContainer ??= ScreenContainer.Create(config, _containerManager, _settings);
                        break;
                    case WindowContainerType.Modal:
                        _modalContainer ??= ModalContainer.Create(config, _containerManager, _settings);
                        break;
                    case WindowContainerType.Activity:
                        _activityContainer ??= ActivityContainer.Create(config, _containerManager, _settings);
                        break;
                }
            }
        }

        private void SubscribeEvents()
        {
            var uiSub = WorldMessenger.Subscriber.Scope<UIScope>();
            _subscriptions.Add(uiSub.Subscribe<ShowModalMessage>(HandleShowModalAsync));
            _subscriptions.Add(uiSub.Subscribe<HideModalMessage>(HandleHideModalAsync));
            _subscriptions.Add(uiSub.Subscribe<HideAllModalsMessage>(msg => HideAllModalsAsync(msg.PlayAnimation)));
            _subscriptions.Add(uiSub.Subscribe<ShowScreenMessage>(HandleShowScreenAsync));
            _subscriptions.Add(uiSub.Subscribe<HideScreenMessage>(HandleHideScreenAsync));
            _subscriptions.Add(uiSub.Subscribe<ShowActivityMessage>(HandleShowActivityAsync));
            _subscriptions.Add(uiSub.Subscribe<HideActivityMessage>(HandleHideActivityAsync));
            _subscriptions.Add(uiSub.Subscribe<BackKeyMessage>(HandleBackKeyAsync));
        }

        private async UniTask HandleShowModalAsync(ShowModalMessage msg)
        {
            if (_modalContainer == null || string.IsNullOrEmpty(msg.ResourcePath)) return;
            if (_isTransitioning || _modalContainer.IsInTransition) return;

            for (int i = 0; i < _modalContainer.Modals.Count; i++)
            {
                if (string.Equals(_modalContainer.Modals[i].ResourcePath, msg.ResourcePath, StringComparison.Ordinal))
                {
                    return;
                }
            }

            EnsureEventSystem();
            _isTransitioning = true;
            try
            {
                var options = new ModalOptions(
                    resourcePath: msg.ResourcePath,
                    playAnimation: msg.PlayAnimation,
                    loadAsync: msg.LoadAsync,
                    backdropAlpha: msg.BackdropAlpha,
                    closeWhenClickOnBackdrop: msg.CloseOnBackdropClick);

                if (msg.Data != null)
                {
                    await _modalContainer.PushAsync(options, msg.Data);
                }
                else
                {
                    await _modalContainer.PushAsync(options);
                }
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        private async UniTask HandleHideModalAsync(HideModalMessage msg)
        {
            if (_modalContainer == null || _modalContainer.Modals.Count == 0) return;
            if (_isTransitioning || _modalContainer.IsInTransition) return;

            _isTransitioning = true;
            try
            {
                _lastClosedFrame = Time.frameCount;
                await _modalContainer.PopAsync(msg.PlayAnimation);
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        private async UniTask HandleShowScreenAsync(ShowScreenMessage msg)
        {
            if (_screenContainer == null || string.IsNullOrEmpty(msg.ResourcePath)) return;
            if (_screenContainer.IsInTransition) return;

            EnsureEventSystem();
            var options = new ScreenOptions(msg.ResourcePath, msg.PlayAnimation, loadAsync: msg.LoadAsync);
            if (msg.Data != null)
            {
                await _screenContainer.PushAsync(options, msg.Data);
            }
            else
            {
                await _screenContainer.PushAsync(options);
            }
        }

        private async UniTask HandleHideScreenAsync(HideScreenMessage msg)
        {
            if (_screenContainer == null || _screenContainer.Screens.Count == 0) return;
            if (_screenContainer.IsInTransition) return;

            await _screenContainer.PopAsync(msg.PlayAnimation);
        }

        private async UniTask HandleShowActivityAsync(ShowActivityMessage msg)
        {
            if (_activityContainer == null || string.IsNullOrEmpty(msg.ResourcePath)) return;
            if (_activityContainer.TryGet(msg.ResourcePath, out _)) return;

            EnsureEventSystem();
            var options = new ActivityOptions(msg.ResourcePath, msg.PlayAnimation, loadAsync: msg.LoadAsync);
            if (msg.Data != null)
            {
                await _activityContainer.ShowAsync(options, msg.Data);
            }
            else
            {
                await _activityContainer.ShowAsync(options);
            }
        }

        private async UniTask HandleHideActivityAsync(HideActivityMessage msg)
        {
            if (_activityContainer == null || string.IsNullOrEmpty(msg.ResourcePath)) return;
            if (!_activityContainer.TryGet(msg.ResourcePath, out _)) return;

            await _activityContainer.HideAsync(msg.ResourcePath, msg.PlayAnimation);
        }

        private async UniTask HandleBackKeyAsync()
        {
            if (_modalContainer == null || _modalContainer.Modals.Count == 0) return;
            if (_isTransitioning || _modalContainer.IsInTransition) return;

            Modal topView = _modalContainer.Current.View;
            if (topView is BaseModal baseModal && !baseModal.CloseOnEscape) return;

            _isTransitioning = true;
            try
            {
                _lastClosedFrame = Time.frameCount;
                await _modalContainer.PopAsync(true);
            }
            finally
            {
                _isTransitioning = false;
            }
        }

        private void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;

            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            var module = esGo.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode) => EnsureEventSystem();

        private void HandleSceneUnloaded(Scene unloadedScene)
        {
            HideAllModalsAsync(false).Forget();
            HideAllActivitiesAsync(false).Forget();
            HideAllScreensAsync(false).Forget();
        }

        #endregion
    }
}
