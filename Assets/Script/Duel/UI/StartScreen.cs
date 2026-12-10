using System.Collections;
using System.Collections.Generic;
using AOG.Core.FirebaseService;
using AOG.Core.PubSub;
using AOG.Core.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;
using ZBase.Foundation.PubSub;

namespace AOG.Duel
{
    /// <summary>
    /// Màn hình Mở Đầu (Prefabs: Assets/Resources/UI/StartScreen.prefab) chạy trong ngăn Screens của UIManager.
    /// Phát tuần tự 3 Video (Intro -> Loop Press To Start -> Outro) rồi chuyển sang MenuScreen qua StageController.
    /// </summary>
    public sealed class StartScreen : BaseScreen
    {
        public const string ResourceKey = "UI/StartScreen";

        [Header("Video Clips")]
        [SerializeField] private VideoClip video1;
        [SerializeField] private VideoClip video2;
        [SerializeField] private VideoClip video3;

        [Header("Video Players")]
        [SerializeField] private VideoPlayer playerA;
        [SerializeField] private VideoPlayer playerB;
        [SerializeField] private VideoPlayer playerC;

        [Header("UI Video Displays")]
        [SerializeField] private RawImage rawImageA;
        [SerializeField] private RawImage rawImageB;
        [SerializeField] private RawImage rawImageC;
        [SerializeField] private CanvasGroup canvasGroupA;
        [SerializeField] private CanvasGroup canvasGroupB;
        [SerializeField] private CanvasGroup canvasGroupC;

        [Header("Audio")]
        [SerializeField] private AudioSource musicSource;
        [SerializeField] private AudioClip backgroundMusic;
        [SerializeField, Range(0f, 1f)] private float musicVolume = 0.5f;

        [Header("UI - Press To Start")]
        [SerializeField] private GameObject pressToStartUI;
        [SerializeField] private CanvasGroup pressToStartCanvasGroup;
        [SerializeField] private Button clickCatcherButton;
        [SerializeField] private float blinkSpeed = 2.5f;
        [SerializeField] private bool allowSkipVideo1 = false;

        private enum Phase
        {
            None,
            Video1,
            Video2,
            Video3,
            TransitioningMenu
        }

        private Phase _currentPhase = Phase.None;
        private bool _isTransitioning;
        private float _phase3StartTime;
        private bool _eventsBound;
        private bool _playerAFailed;
        private bool _playerBFailed;
        private bool _playerCFailed;

        private RenderTexture _rtA;
        private RenderTexture _rtB;
        private RenderTexture _rtC;
        private readonly List<ISubscription> _audioSubs = new();

        private RectTransform _googlePanelRect;
        private Button _googleSignInButton;
        private TMP_Text _googleButtonLabel;
        private TMP_Text _googleStatusLabel;
        private bool _isGoogleSignInBusy;
        private bool _hasCustomStatusMessage;
        private string _customStatusMessage;
        private bool _customStatusSuccess;

        public override void OnShow()
        {
            base.OnShow();
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;

            BindButtonAndEvents();
            EnsureGoogleSignInOverlay();
            UpdateGoogleOverlayVisibility(false);
            SetupRenderTextures();
            SetupVideoPlayers();
            SetupAudio();

            if (pressToStartUI != null) pressToStartUI.SetActive(true);
            if (pressToStartCanvasGroup != null) pressToStartCanvasGroup.alpha = 0f;

            PlayPhase1();
        }

        public override void OnHide()
        {
            StopAllCoroutines();
            ClearAudioSubscriptions();
            FirebaseGameService.OnCloudDataUpdated -= RefreshGoogleOverlay;
            UpdateGoogleOverlayVisibility(false);
            StopAllPlayback();
            ReleaseAllRenderTextures();
            base.OnHide();
        }

        protected override void OnDestroy()
        {
            ClearAudioSubscriptions();
            UnbindVideoPlayerCallbacks(playerA, OnPlayerALoopPoint);
            UnbindVideoPlayerCallbacks(playerB, null);
            UnbindVideoPlayerCallbacks(playerC, OnPlayerCLoopPoint);
            ReleaseAllRenderTextures();
            base.OnDestroy();
        }

        private void BindButtonAndEvents()
        {
            if (!_eventsBound)
            {
                _eventsBound = true;
                if (clickCatcherButton != null)
                {
                    clickCatcherButton.onClick.AddListener(OnScreenClicked);
                }
            }

            ClearAudioSubscriptions();
            var sub = WorldMessenger.Subscriber.Scope<SettingsScope>();
            _audioSubs.Add(sub.Subscribe<AudioSettingsChangedMessage>((AudioSettingsChangedMessage _) => ApplyMusicVolume()));

            FirebaseGameService.OnCloudDataUpdated -= RefreshGoogleOverlay;
            FirebaseGameService.OnCloudDataUpdated += RefreshGoogleOverlay;
        }

        private void ClearAudioSubscriptions()
        {
            for (int i = 0; i < _audioSubs.Count; i++) _audioSubs[i]?.Dispose();
            _audioSubs.Clear();
        }

        private void SetupAudio()
        {
            if (musicSource == null) musicSource = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();

            if (backgroundMusic != null)
            {
                musicSource.clip = backgroundMusic;
                musicSource.loop = true;
                musicSource.playOnAwake = false;
                ApplyMusicVolume();
                if (!musicSource.isPlaying) musicSource.Play();
            }
        }

        private void ApplyMusicVolume()
        {
            if (musicSource == null) return;
            float vol = musicVolume * PlayerPrefs.GetFloat("BGM_Volume", 0.5f);
            musicSource.volume = Mathf.Clamp01(vol);
        }

        private void SetupRenderTextures()
        {
            int width = 1920;
            int height = 1008;
            if (video1 != null && video1.width > 0 && video1.height > 0)
            {
                width = (int)video1.width;
                height = (int)video1.height;
            }

            if (_rtA == null) _rtA = CreateRT("RT_VideoA", width, height);
            if (_rtB == null) _rtB = CreateRT("RT_VideoB", width, height);
            if (_rtC == null) _rtC = CreateRT("RT_VideoC", width, height);

            AssignRT(rawImageA, canvasGroupA, _rtA);
            AssignRT(rawImageB, canvasGroupB, _rtB);
            AssignRT(rawImageC, canvasGroupC, _rtC);
        }

        private static void AssignRT(RawImage img, CanvasGroup cg, RenderTexture rt)
        {
            if (img != null)
            {
                img.texture = rt;
                img.raycastTarget = false;
                img.enabled = true;
            }
            if (cg != null)
            {
                cg.alpha = 0f;
                cg.blocksRaycasts = false;
            }
        }

        private static RenderTexture CreateRT(string rtName, int w, int h)
        {
            var rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32)
            {
                name = rtName,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            rt.Create();
            return rt;
        }

        private void SetupVideoPlayers()
        {
            ConfigurePlayer(playerA, _rtA);
            ConfigurePlayer(playerB, _rtB);
            ConfigurePlayer(playerC, _rtC);

            BindVideoPlayerCallbacks(playerA, OnPlayerALoopPoint);
            BindVideoPlayerCallbacks(playerB, null);
            BindVideoPlayerCallbacks(playerC, OnPlayerCLoopPoint);
        }

        private void BindVideoPlayerCallbacks(VideoPlayer vp, VideoPlayer.EventHandler onLoopPoint)
        {
            if (vp == null) return;
            vp.errorReceived -= OnVideoPlayerError;
            vp.errorReceived += OnVideoPlayerError;
            if (onLoopPoint != null)
            {
                vp.loopPointReached -= onLoopPoint;
                vp.loopPointReached += onLoopPoint;
            }
        }

        private void UnbindVideoPlayerCallbacks(VideoPlayer vp, VideoPlayer.EventHandler onLoopPoint)
        {
            if (vp == null) return;
            vp.errorReceived -= OnVideoPlayerError;
            if (onLoopPoint != null)
            {
                vp.loopPointReached -= onLoopPoint;
            }
        }

        private void OnVideoPlayerError(VideoPlayer source, string message)
        {
            Debug.LogWarning($"[StartScreen] VideoPlayer loi ({source?.name}): {message}");
            if (source == playerA)
            {
                _playerAFailed = true;
                if (_currentPhase == Phase.Video1 && !source.isPrepared && !source.isPlaying)
                {
                    _isTransitioning = false;
                    SwitchToPhase2();
                }
            }
            else if (source == playerB)
            {
                _playerBFailed = true;
                if (_currentPhase == Phase.Video2 && !source.isPlaying)
                {
                    SetDisplayVisibility(showA: false, showB: true, showC: false);
                    _isTransitioning = false;
                }
            }
            else if (source == playerC)
            {
                _playerCFailed = true;
                if (_currentPhase == Phase.Video3 && !source.isPlaying)
                {
                    _isTransitioning = false;
                    GoToMenu();
                }
            }
        }

        private static void ConfigurePlayer(VideoPlayer vp, RenderTexture target)
        {
            if (vp == null) return;
            vp.playOnAwake = false;
            vp.waitForFirstFrame = true;
            vp.skipOnDrop = true;
            vp.timeReference = VideoTimeReference.InternalTime;
            vp.playbackSpeed = 1f;
            vp.renderMode = VideoRenderMode.RenderTexture;
            vp.targetTexture = target;
            vp.audioOutputMode = VideoAudioOutputMode.None;
        }

        private void PlayPhase1()
        {
            StopAllCoroutines();
            _currentPhase = Phase.Video1;
            _isTransitioning = false;
            _playerAFailed = false;
            _playerBFailed = false;
            _playerCFailed = false;
            SetDisplayVisibility(showA: true, showB: false, showC: false);

            if (playerA != null && video1 != null)
            {
                playerA.clip = video1;
                playerA.isLooping = false;
            }
            if (playerB != null && video2 != null)
            {
                playerB.clip = video2;
                playerB.isLooping = true;
            }
            if (playerC != null && video3 != null)
            {
                playerC.clip = video3;
                playerC.isLooping = false;
            }

            StartCoroutine(PrepareAndPlayRoutine());
        }

        private static IEnumerator PrepareWithTimeout(VideoPlayer vp, float timeoutSeconds, System.Func<bool> hasFailed)
        {
            if (vp == null || vp.isPrepared) yield break;
            vp.Prepare();
            float elapsed = 0f;
            int frames = 0;
            while (vp != null && !vp.isPrepared)
            {
                if (hasFailed != null && hasFailed()) yield break;
                // Cap delta per frame so startup/shader/Firebase hitches in Editor don't prematurely time out Video 1.
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                frames++;
                if (elapsed >= timeoutSeconds && frames >= 10) yield break;
                yield return null;
            }
        }

        private IEnumerator PrepareAndPlayRoutine()
        {
            if (playerA != null && video1 != null)
            {
                yield return PrepareWithTimeout(playerA, 8f, () => _playerAFailed);
                if (_currentPhase != Phase.Video1) yield break;
                if (playerA == null || !playerA.isPrepared || _playerAFailed)
                {
                    Debug.LogWarning("[StartScreen] Video1 Prepare timeout hoac loi -> chuyen sang Phase 2 (Press to start).");
                    SwitchToPhase2();
                    yield break;
                }
                playerA.Play();

                // Chỉ giữ MỘT bộ giải mã video chạy tại một thời điểm: giải mã song song 2-3 video là nguyên nhân gây giật,
                // nhất là trên điện thoại. Video 2 chỉ được chuẩn bị khi Video 1 sắp hết (còn ~1.5s);
                // Video 3 chỉ được chuẩn bị khi người chơi bấm bắt đầu (xem PlayVideo3AndShowRoutine).
                const float PrepareNextLeadSeconds = 1.5f;
                while (_currentPhase == Phase.Video1 && playerA != null)
                {
                    double length = playerA.length;
                    if (length > 0.1 && length - playerA.time <= PrepareNextLeadSeconds) break;
                    yield return null;
                }
            }
            else
            {
                SwitchToPhase2();
                yield break;
            }

            if (_currentPhase != Phase.Video1) yield break;

            if (playerB != null && video2 != null && !playerB.isPrepared && !_playerBFailed)
            {
                yield return PrepareWithTimeout(playerB, 8f, () => _playerBFailed);
            }
        }

        private void SwitchToPhase2()
        {
            if (_isTransitioning || _currentPhase == Phase.Video2) return;
            _isTransitioning = true;
            _currentPhase = Phase.Video2;

            if (playerB != null && video2 != null)
            {
                StartCoroutine(PlayVideo2AndShowRoutine());
            }
            else
            {
                SetDisplayVisibility(showA: false, showB: true, showC: false);
                _isTransitioning = false;
            }
        }

        private IEnumerator PlayVideo2AndShowRoutine()
        {
            if (playerB != null && !playerB.isPrepared && !_playerBFailed)
            {
                yield return PrepareWithTimeout(playerB, 8f, () => _playerBFailed);
            }

            if (playerB != null && playerB.isPrepared && !_playerBFailed)
            {
                playerB.Play();
                float timer = 0f;
                while (playerB.frame < 1 && timer < 0.5f)
                {
                    timer += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                    yield return null;
                }
            }
            else
            {
                Debug.LogWarning("[StartScreen] Video2 Prepare timeout hoac loi -> giu Press to start cho nguoi choi cham.");
            }

            SetDisplayVisibility(showA: false, showB: true, showC: false);
            if (playerA != null && playerA.isPlaying) playerA.Stop();
            _isTransitioning = false;
        }

        private void SwitchToPhase3()
        {
            if (_isTransitioning || _currentPhase == Phase.Video3 || _currentPhase == Phase.TransitioningMenu) return;
            _isTransitioning = true;
            _currentPhase = Phase.Video3;
            _phase3StartTime = Time.unscaledTime;

            if (ButtonAudioManager.Instance != null) ButtonAudioManager.PlayClick();

            if (pressToStartCanvasGroup != null) pressToStartCanvasGroup.alpha = 0f;

            if (playerC != null && video3 != null)
            {
                StartCoroutine(PlayVideo3AndShowRoutine());
            }
            else
            {
                GoToMenu();
            }
        }

        private IEnumerator PlayVideo3AndShowRoutine()
        {
            if (playerC != null && !playerC.isPrepared && !_playerCFailed)
            {
                yield return PrepareWithTimeout(playerC, 6f, () => _playerCFailed);
            }

            if (playerC == null || !playerC.isPrepared || _playerCFailed)
            {
                _isTransitioning = false;
                GoToMenu();
                yield break;
            }

            playerC.Play();
            float timer = 0f;
            while (playerC.frame < 1 && timer < 0.5f)
            {
                timer += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                yield return null;
            }

            SetDisplayVisibility(showA: false, showB: false, showC: true);
            if (playerB != null && playerB.isPlaying) playerB.Stop();
            _isTransitioning = false;
        }

        private void SetDisplayVisibility(bool showA, bool showB, bool showC)
        {
            if (canvasGroupA != null) canvasGroupA.alpha = showA ? 1f : 0f;
            if (canvasGroupB != null) canvasGroupB.alpha = showB ? 1f : 0f;
            if (canvasGroupC != null) canvasGroupC.alpha = showC ? 1f : 0f;
            UpdateGoogleOverlayVisibility(showB && _currentPhase == Phase.Video2);
        }

        private void EnsureGoogleSignInOverlay()
        {
            if (_googlePanelRect != null)
            {
                RefreshGoogleOverlay();
                return;
            }

            if (pressToStartUI != null)
            {
                RectTransform ptsRect = pressToStartUI.transform as RectTransform;
                if (ptsRect != null && ptsRect.anchoredPosition.y < -350f)
                {
                    ptsRect.anchoredPosition = new Vector2(ptsRect.anchoredPosition.x, -310f);
                }
            }

            GameObject panelObj = new GameObject("GoogleAuthOverlay", typeof(RectTransform));
            panelObj.transform.SetParent(transform, false);
            panelObj.transform.SetAsLastSibling();

            _googlePanelRect = panelObj.GetComponent<RectTransform>();
            _googlePanelRect.anchorMin = new Vector2(0.5f, 0.5f);
            _googlePanelRect.anchorMax = new Vector2(0.5f, 0.5f);
            _googlePanelRect.anchoredPosition = new Vector2(0f, -425f);
            _googlePanelRect.sizeDelta = new Vector2(440f, 108f);

            // Nut trang Continue with Google
            GameObject btnObj = new GameObject("ContinueWithGoogleBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            btnObj.transform.SetParent(_googlePanelRect, false);
            RectTransform btnRect = btnObj.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(0.5f, 1f);
            btnRect.anchorMax = new Vector2(0.5f, 1f);
            btnRect.pivot = new Vector2(0.5f, 1f);
            btnRect.anchoredPosition = Vector2.zero;
            btnRect.sizeDelta = new Vector2(410f, 60f);

            Image btnImg = btnObj.GetComponent<Image>();
            btnImg.color = Color.white;

            Outline outline = btnObj.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.45f);
            outline.effectDistance = new Vector2(2f, -2f);

            _googleSignInButton = btnObj.GetComponent<Button>();
            _googleSignInButton.targetGraphic = btnImg;
            _googleSignInButton.onClick.AddListener(HandleContinueWithGoogleClicked);

            // Huy hieu chu G mau Google ben trai
            GameObject badgeObj = new GameObject("GoogleBadge", typeof(RectTransform), typeof(Image));
            badgeObj.transform.SetParent(btnRect, false);
            RectTransform badgeRect = badgeObj.GetComponent<RectTransform>();
            badgeRect.anchorMin = new Vector2(0f, 0.5f);
            badgeRect.anchorMax = new Vector2(0f, 0.5f);
            badgeRect.pivot = new Vector2(0f, 0.5f);
            badgeRect.anchoredPosition = new Vector2(14f, 0f);
            badgeRect.sizeDelta = new Vector2(36f, 36f);
            Image badgeImg = badgeObj.GetComponent<Image>();
            badgeImg.color = new Color(0.11f, 0.45f, 0.91f, 1f);
            badgeImg.raycastTarget = false;

            GameObject gTxtObj = new GameObject("G", typeof(RectTransform));
            gTxtObj.transform.SetParent(badgeRect, false);
            RectTransform gRt = gTxtObj.GetComponent<RectTransform>();
            gRt.anchorMin = Vector2.zero;
            gRt.anchorMax = Vector2.one;
            gRt.offsetMin = Vector2.zero;
            gRt.offsetMax = Vector2.zero;
            TextMeshProUGUI gTmp = gTxtObj.AddComponent<TextMeshProUGUI>();
            gTmp.text = "G";
            gTmp.fontSize = 24f;
            gTmp.fontStyle = FontStyles.Bold;
            gTmp.alignment = TextAlignmentOptions.Center;
            gTmp.color = Color.white;
            gTmp.raycastTarget = false;

            // Chu Continue with Google
            GameObject lblObj = new GameObject("Label", typeof(RectTransform));
            lblObj.transform.SetParent(btnRect, false);
            RectTransform lblRt = lblObj.GetComponent<RectTransform>();
            lblRt.anchorMin = Vector2.zero;
            lblRt.anchorMax = Vector2.one;
            lblRt.offsetMin = new Vector2(56f, 0f);
            lblRt.offsetMax = new Vector2(-12f, 0f);
            _googleButtonLabel = lblObj.AddComponent<TextMeshProUGUI>();
            _googleButtonLabel.enableAutoSizing = true;
            _googleButtonLabel.fontSizeMin = 15f;
            _googleButtonLabel.fontSizeMax = 24f;
            _googleButtonLabel.fontSize = 24f;
            _googleButtonLabel.fontStyle = FontStyles.Bold;
            _googleButtonLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _googleButtonLabel.overflowMode = TextOverflowModes.Ellipsis;
            _googleButtonLabel.alignment = TextAlignmentOptions.Center;
            _googleButtonLabel.color = new Color(0.13f, 0.14f, 0.16f, 1f);
            _googleButtonLabel.raycastTarget = false;

            // Status / Go y nho ben duoi nut (co nen toi de doc ro tren video)
            GameObject statusObj = new GameObject("StatusText", typeof(RectTransform), typeof(Image));
            statusObj.transform.SetParent(_googlePanelRect, false);
            RectTransform statusRt = statusObj.GetComponent<RectTransform>();
            statusRt.anchorMin = new Vector2(0.5f, 0f);
            statusRt.anchorMax = new Vector2(0.5f, 0f);
            statusRt.pivot = new Vector2(0.5f, 0f);
            statusRt.anchoredPosition = Vector2.zero;
            statusRt.sizeDelta = new Vector2(680f, 36f);
            Image statusBg = statusObj.GetComponent<Image>();
            statusBg.color = new Color(0.05f, 0.06f, 0.10f, 0.78f);
            statusBg.raycastTarget = false;

            GameObject statusTextObj = new GameObject("Text", typeof(RectTransform));
            statusTextObj.transform.SetParent(statusRt, false);
            RectTransform statusTextRt = statusTextObj.GetComponent<RectTransform>();
            statusTextRt.anchorMin = Vector2.zero;
            statusTextRt.anchorMax = Vector2.one;
            statusTextRt.offsetMin = new Vector2(12f, 2f);
            statusTextRt.offsetMax = new Vector2(-12f, -2f);
            _googleStatusLabel = statusTextObj.AddComponent<TextMeshProUGUI>();
            _googleStatusLabel.enableAutoSizing = true;
            _googleStatusLabel.fontSizeMin = 13f;
            _googleStatusLabel.fontSizeMax = 18f;
            _googleStatusLabel.fontSize = 18f;
            _googleStatusLabel.fontStyle = FontStyles.Bold;
            _googleStatusLabel.alignment = TextAlignmentOptions.Center;
            _googleStatusLabel.color = new Color(0.95f, 0.95f, 0.95f, 0.95f);
            _googleStatusLabel.raycastTarget = false;

            _hasCustomStatusMessage = false;
            RefreshGoogleOverlay();
        }

        private void UpdateGoogleOverlayVisibility(bool visible)
        {
            if (_googlePanelRect == null) return;
            _googlePanelRect.gameObject.SetActive(visible);
            if (visible)
            {
                _googlePanelRect.SetAsLastSibling();
                RefreshGoogleOverlay();
            }
        }

        private void RefreshGoogleOverlay()
        {
            if (_googlePanelRect == null || _googleButtonLabel == null || _googleStatusLabel == null) return;
            if (_isGoogleSignInBusy) return;

            bool linked = FirebaseGameService.HasInstance && FirebaseGameService.Instance.IsGoogleLinked;
            if (linked)
            {
                string email = FirebaseGameService.Instance.GoogleEmail;
                string label = !string.IsNullOrEmpty(email) ? email : FirebaseGameService.Instance.PlayerName;
                _googleButtonLabel.text = $"Google: {label}";
            }
            else
            {
                _googleButtonLabel.text = "Continue with Google";
            }

            if (_hasCustomStatusMessage && !string.IsNullOrEmpty(_customStatusMessage))
            {
                _googleStatusLabel.text = _customStatusMessage;
                _googleStatusLabel.color = _customStatusSuccess
                    ? new Color(0.45f, 0.96f, 0.55f, 1f)
                    : new Color(1f, 0.82f, 0.35f, 1f);
                return;
            }

            if (linked)
            {
                _googleStatusLabel.text = "Đã kết nối Google • Chạm màn hình để vào game";
                _googleStatusLabel.color = new Color(0.45f, 0.96f, 0.55f, 1f);
            }
            else
            {
                _googleStatusLabel.text = "Chế độ Khách • Bấm nút trên để lưu qua Google, hoặc chạm màn hình để vào";
                _googleStatusLabel.color = new Color(0.95f, 0.95f, 0.95f, 0.95f);
            }
        }

        private void HandleContinueWithGoogleClicked()
        {
            if (ButtonAudioManager.Instance != null) ButtonAudioManager.PlayClick();
            if (!FirebaseGameService.HasInstance)
            {
                _hasCustomStatusMessage = true;
                _customStatusSuccess = false;
                _customStatusMessage = "Firebase đang khởi tạo, thử lại sau 1 giây...";
                RefreshGoogleOverlay();
                return;
            }

            _isGoogleSignInBusy = true;
            _hasCustomStatusMessage = false;
            if (_googleSignInButton != null) _googleSignInButton.interactable = false;
            if (_googleStatusLabel != null)
            {
                _googleStatusLabel.text = "Đang mở đăng nhập Google...";
                _googleStatusLabel.color = new Color(0.65f, 0.85f, 1f, 1f);
            }

            bool switchIfLinked = FirebaseGameService.Instance.IsGoogleLinked;
            FirebaseGameService.Instance.ContinueWithGoogle(switchIfLinked, (success, message) =>
            {
                _isGoogleSignInBusy = false;
                if (_googleSignInButton != null) _googleSignInButton.interactable = true;
                _hasCustomStatusMessage = !string.IsNullOrEmpty(message);
                _customStatusSuccess = success;
                _customStatusMessage = message;
                RefreshGoogleOverlay();
            });
        }

        private bool IsPointerOverGoogleUi()
        {
            if (_googlePanelRect == null || !_googlePanelRect.gameObject.activeInHierarchy) return false;
            if (EventSystem.current == null) return false;

            var pointerData = new PointerEventData(EventSystem.current);
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
            {
                pointerData.position = Touchscreen.current.primaryTouch.position.ReadValue();
            }
            else if (Mouse.current != null)
            {
                pointerData.position = Mouse.current.position.ReadValue();
            }
            else
            {
                return false;
            }

            var results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointerData, results);
            for (int i = 0; i < results.Count; i++)
            {
                Transform hitT = results[i].gameObject != null ? results[i].gameObject.transform : null;
                if (hitT != null && hitT.IsChildOf(_googlePanelRect))
                {
                    return true;
                }
            }
            return false;
        }

        private void Update()
        {
            if (!IsShowing) return;

            if (_currentPhase == Phase.Video1)
            {
                if (allowSkipVideo1 && CheckAnyInput()) SwitchToPhase2();
            }
            else if (_currentPhase == Phase.Video2)
            {
                if (pressToStartCanvasGroup != null)
                {
                    float t = (Mathf.Sin(Time.unscaledTime * blinkSpeed) + 1f) * 0.5f;
                    pressToStartCanvasGroup.alpha = Mathf.Lerp(0.25f, 1f, t);
                }

                // Chỉ kiểm tra "chạm vào nút Google" khi thật sự có thao tác: RaycastAll mỗi khung hình sinh rác (GC) và làm video giật.
                if (!_isGoogleSignInBusy && CheckAnyInput() && !IsPointerOverGoogleUi())
                {
                    SwitchToPhase3();
                }
            }
            else if (_currentPhase == Phase.Video3)
            {
                if (Time.unscaledTime - _phase3StartTime > 0.8f && CheckAnyInput())
                {
                    GoToMenu();
                }
            }
        }

        public void OnScreenClicked()
        {
            if (_isGoogleSignInBusy || IsPointerOverGoogleUi()) return;
            if (_currentPhase == Phase.Video1 && allowSkipVideo1) SwitchToPhase2();
            else if (_currentPhase == Phase.Video2) SwitchToPhase3();
            else if (_currentPhase == Phase.Video3 && Time.unscaledTime - _phase3StartTime > 0.8f) GoToMenu();
        }

        private void OnPlayerALoopPoint(VideoPlayer source)
        {
            if (_currentPhase == Phase.Video1) SwitchToPhase2();
        }

        private void OnPlayerCLoopPoint(VideoPlayer source)
        {
            if (_currentPhase == Phase.Video3) GoToMenu();
        }

        private void GoToMenu()
        {
            if (_currentPhase == Phase.TransitioningMenu) return;
            _currentPhase = Phase.TransitioningMenu;

            if (ButtonAudioManager.Instance != null) ButtonAudioManager.PlayClick();
            StopAllPlayback();

            if (StageController.HasInstance)
            {
                StageController.Instance.OpenMenuFromStart();
            }
            else
            {
                LobbyCharacterStage.SetStageActive(true);
                WorldMessenger.Publisher.Scope<UIScope>().Publish(
                    new ShowScreenMessage(MenuScreen.ResourceKey, null, playAnimation: false, loadAsync: false),
                    logger: WorldMessenger.QuietLogger);
            }
        }

        private void StopAllPlayback()
        {
            if (musicSource != null && musicSource.isPlaying) musicSource.Stop();
            if (playerA != null && playerA.isPlaying) playerA.Stop();
            if (playerB != null && playerB.isPlaying) playerB.Stop();
            if (playerC != null && playerC.isPlaying) playerC.Stop();
        }

        private void ReleaseAllRenderTextures()
        {
            if (playerA != null) playerA.targetTexture = null;
            if (playerB != null) playerB.targetTexture = null;
            if (playerC != null) playerC.targetTexture = null;

            DestroyRT(ref _rtA);
            DestroyRT(ref _rtB);
            DestroyRT(ref _rtC);
        }

        private static void DestroyRT(ref RenderTexture rt)
        {
            if (rt == null) return;
            if (rt.IsCreated()) rt.Release();
            Destroy(rt);
            rt = null;
        }

        private static bool CheckAnyInput()
        {
            if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) return true;
            if (Mouse.current != null && (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame)) return true;
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) return true;
            if (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.startButton.wasPressedThisFrame)) return true;
            return false;
        }
    }
}
