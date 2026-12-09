using System.Collections;
using System.Collections.Generic;
using AOG.Core.PubSub;
using AOG.Core.UI;
using UnityEngine;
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

        public override void OnShow()
        {
            base.OnShow();
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;

            BindButtonAndEvents();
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

                // Let Video 1 render smoothly before preparing playerB/playerC decoders.
                float warmup = 0f;
                while (_currentPhase == Phase.Video1 && warmup < 0.5f)
                {
                    warmup += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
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

            if (_currentPhase != Phase.Video1) yield break;

            if (playerC != null && video3 != null && !playerC.isPrepared && !_playerCFailed)
            {
                yield return PrepareWithTimeout(playerC, 8f, () => _playerCFailed);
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

                if (CheckAnyInput()) SwitchToPhase3();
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
