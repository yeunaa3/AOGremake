using System;
using System.Collections.Generic;
using AOG.Core.PubSub;
using AOG.Core.UI;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace AOG.Duel
{
    /// <summary>
    /// Popup Cài đặt (Âm lượng, Toàn màn hình, Điều khiển PVP, và Tiếp tục / Về Menu khi dừng trận).
    /// Giao diện nằm sẵn trong Prefab Resources/UI/SettingsModal.prefab; script chỉ xử lý logic.
    /// </summary>
    public sealed class SettingsModal : BaseModal
    {
        [Serializable]
        public struct KeybindSlotRef
        {
            public int playerIndex;
            public int actionType; // 0 = MoveLeft, 1 = MoveRight, 2 = Skill
            public int slot;
            public Button button;
            public Image background;
            public TMP_Text label;
        }

        [Header("Header & Tabs")]
        [SerializeField] private Button closeButton;
        [SerializeField] private Button audioTabButton;
        [SerializeField] private Image audioTabImage;
        [SerializeField] private TMP_Text audioTabText;
        [SerializeField] private Button controlsTabButton;
        [SerializeField] private Image controlsTabImage;
        [SerializeField] private TMP_Text controlsTabText;
        [SerializeField] private GameObject audioTabContent;
        [SerializeField] private GameObject controlsTabContent;

        [Header("Audio & System")]
        [SerializeField] private Slider masterSlider;
        [SerializeField] private TMP_Text masterPercentText;
        [SerializeField] private Slider bgmSlider;
        [SerializeField] private TMP_Text bgmPercentText;
        [SerializeField] private Slider sfxSlider;
        [SerializeField] private TMP_Text sfxPercentText;
        [SerializeField] private Toggle fullscreenToggle;

        [Header("Controls & PVP")]
        [SerializeField] private Button p2ModeButton;
        [SerializeField] private TMP_Text p2ModeText;
        [SerializeField] private Button resetKeysButton;
        [SerializeField] private List<KeybindSlotRef> keybindSlots = new();

        [Header("In-Match Footer (Chỉ hiện khi mở trong trận)")]
        [SerializeField] private GameObject matchFooterGroup;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button returnMenuButton;

        private int _currentTab;
        private bool _isInMatchMode;
        private bool _pausedTimeScale;
        private bool _isRebinding;
        private int _rebindPlayerIndex;
        private int _rebindActionType;
        private int _rebindSkillSlot;
        private Image _activeRebindBg;
        private TMP_Text _activeRebindTxt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySavedSettingsOnBoot()
        {
            AudioListener.volume = PlayerPrefs.GetFloat("Master_Volume", 1f);
            int fullscreen = PlayerPrefs.GetInt("Fullscreen", Screen.fullScreen ? 1 : 0);
            Screen.fullScreen = fullscreen == 1;
        }

        protected override void Awake()
        {
            base.Awake();
            BindEvents();
        }

        public override void OnInitialize(object data)
        {
            _isInMatchMode = data is bool inMatch && inMatch;
            if (matchFooterGroup != null)
            {
                matchFooterGroup.SetActive(_isInMatchMode);
            }
        }

        public override void OnShow()
        {
            base.OnShow();
            if (_isInMatchMode)
            {
                Time.timeScale = 0f;
                _pausedTimeScale = true;
            }

            SyncUiFromPrefs();
            SelectTab(_currentTab);
        }

        public override void OnHide()
        {
            CancelRebind();
            PlayerPrefs.Save();

            if (_pausedTimeScale)
            {
                Time.timeScale = 1f;
                _pausedTimeScale = false;
            }

            base.OnHide();
        }

        private void Update()
        {
            if (!_isRebinding || Keyboard.current == null) return;

            if (Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                CancelRebind();
                return;
            }

            foreach (KeyControl keyControl in Keyboard.current.allKeys)
            {
                if (keyControl.wasPressedThisFrame && keyControl.keyCode != Key.None)
                {
                    ApplyRebind(keyControl.keyCode);
                    break;
                }
            }
        }

        private void BindEvents()
        {
            if (closeButton != null) closeButton.onClick.AddListener(() => CloseSelf());
            if (resumeButton != null) resumeButton.onClick.AddListener(() => CloseSelf());
            if (returnMenuButton != null) returnMenuButton.onClick.AddListener(HandleReturnMenuClicked);

            if (audioTabButton != null) audioTabButton.onClick.AddListener(() => SelectTab(0));
            if (controlsTabButton != null) controlsTabButton.onClick.AddListener(() => SelectTab(1));

            if (masterSlider != null) masterSlider.onValueChanged.AddListener(OnMasterVolumeChanged);
            if (bgmSlider != null) bgmSlider.onValueChanged.AddListener(OnBgmVolumeChanged);
            if (sfxSlider != null) sfxSlider.onValueChanged.AddListener(OnSfxVolumeChanged);
            if (fullscreenToggle != null) fullscreenToggle.onValueChanged.AddListener(OnFullscreenChanged);

            if (p2ModeButton != null) p2ModeButton.onClick.AddListener(CycleP2Mode);
            if (resetKeysButton != null) resetKeysButton.onClick.AddListener(HandleResetKeys);

            for (int i = 0; i < keybindSlots.Count; i++)
            {
                KeybindSlotRef slotRef = keybindSlots[i];
                if (slotRef.button != null)
                {
                    slotRef.button.onClick.AddListener(() => StartRebind(slotRef));
                }
            }
        }

        private void SyncUiFromPrefs()
        {
            float master = PlayerPrefs.GetFloat("Master_Volume", 1f);
            float bgm = PlayerPrefs.GetFloat("BGM_Volume", 0.5f);
            float sfx = PlayerPrefs.GetFloat("SFX_Volume", 0.8f);

            if (masterSlider != null) masterSlider.SetValueWithoutNotify(master);
            if (masterPercentText != null) masterPercentText.text = $"{Mathf.RoundToInt(master * 100)}%";

            if (bgmSlider != null) bgmSlider.SetValueWithoutNotify(bgm);
            if (bgmPercentText != null) bgmPercentText.text = $"{Mathf.RoundToInt(bgm * 100)}%";

            if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(sfx);
            if (sfxPercentText != null) sfxPercentText.text = $"{Mathf.RoundToInt(sfx * 100)}%";

            if (fullscreenToggle != null) fullscreenToggle.SetIsOnWithoutNotify(Screen.fullScreen);

            RefreshP2ModeButton();
            RefreshAllKeyLabels();
        }

        private void SelectTab(int index)
        {
            _currentTab = index;
            CancelRebind();

            if (audioTabContent != null) audioTabContent.SetActive(index == 0);
            if (controlsTabContent != null) controlsTabContent.SetActive(index == 1);

            Color activeBg = new Color(0.2f, 0.52f, 0.85f, 1f);
            Color inactiveBg = new Color(0.14f, 0.18f, 0.25f, 1f);

            if (audioTabImage != null) audioTabImage.color = index == 0 ? activeBg : inactiveBg;
            if (controlsTabImage != null) controlsTabImage.color = index == 1 ? activeBg : inactiveBg;
            if (audioTabText != null) audioTabText.color = index == 0 ? Color.white : new Color(0.65f, 0.7f, 0.78f);
            if (controlsTabText != null) controlsTabText.color = index == 1 ? Color.white : new Color(0.65f, 0.7f, 0.78f);

            if (index == 1)
            {
                RefreshP2ModeButton();
                RefreshAllKeyLabels();
            }
        }

        private void OnMasterVolumeChanged(float v)
        {
            AudioListener.volume = v;
            PlayerPrefs.SetFloat("Master_Volume", v);
            if (masterPercentText != null) masterPercentText.text = $"{Mathf.RoundToInt(v * 100)}%";
            PublishAudioChanged();
        }

        private void OnBgmVolumeChanged(float v)
        {
            PlayerPrefs.SetFloat("BGM_Volume", v);
            if (bgmPercentText != null) bgmPercentText.text = $"{Mathf.RoundToInt(v * 100)}%";
            PublishAudioChanged();
        }

        private void OnSfxVolumeChanged(float v)
        {
            PlayerPrefs.SetFloat("SFX_Volume", v);
            if (sfxPercentText != null) sfxPercentText.text = $"{Mathf.RoundToInt(v * 100)}%";
            PublishAudioChanged();
        }

        private static void OnFullscreenChanged(bool val)
        {
            Screen.fullScreen = val;
            PlayerPrefs.SetInt("Fullscreen", val ? 1 : 0);
        }

        private static void PublishAudioChanged()
        {
            WorldMessenger.Publisher.Scope<SettingsScope>().Publish(new AudioSettingsChangedMessage(
                PlayerPrefs.GetFloat("Master_Volume", 1f),
                PlayerPrefs.GetFloat("BGM_Volume", 0.5f),
                PlayerPrefs.GetFloat("SFX_Volume", 0.8f)), logger: WorldMessenger.QuietLogger);
        }

        private void CycleP2Mode()
        {
            P2LoadoutMode mode = GameModeManager.P2Mode;
            GameModeManager.P2Mode = (P2LoadoutMode)(((int)mode + 1) % 3);
            RefreshP2ModeButton();
        }

        private void RefreshP2ModeButton()
        {
            if (p2ModeText == null) return;
            p2ModeText.text = GameModeManager.P2Mode switch
            {
                P2LoadoutMode.Random => "NGẪU NHIÊN (Mỗi trận 1 bộ chiêu & cung khác biệt)",
                P2LoadoutMode.UseSet2 => "DÙNG SET KỸ NĂNG II (Tự chọn trong màn Loadout)",
                P2LoadoutMode.Mirror => "GIỐNG PLAYER 1 (Solo Mirror cùng chiêu)",
                _ => "NGẪU NHIÊN"
            };
        }

        private void HandleResetKeys()
        {
            CancelRebind();
            KeybindingManager.ResetToDefaults();
            RefreshAllKeyLabels();
        }

        private void StartRebind(KeybindSlotRef slotRef)
        {
            CancelRebind();
            _isRebinding = true;
            _rebindPlayerIndex = slotRef.playerIndex;
            _rebindActionType = slotRef.actionType;
            _rebindSkillSlot = slotRef.slot;
            _activeRebindBg = slotRef.background;
            _activeRebindTxt = slotRef.label;

            if (_activeRebindBg != null) _activeRebindBg.color = new Color(0.7f, 0.5f, 0.1f, 1f);
            if (_activeRebindTxt != null)
            {
                _activeRebindTxt.text = "[ Bấm phím... ]";
                _activeRebindTxt.color = Color.white;
            }
        }

        private void CancelRebind()
        {
            if (!_isRebinding) return;
            _isRebinding = false;
            RefreshAllKeyLabels();
            _activeRebindBg = null;
            _activeRebindTxt = null;
        }

        private void ApplyRebind(Key newKey)
        {
            if (_rebindActionType == 0) KeybindingManager.SetMoveLeft(_rebindPlayerIndex, newKey);
            else if (_rebindActionType == 1) KeybindingManager.SetMoveRight(_rebindPlayerIndex, newKey);
            else KeybindingManager.SetSkill(_rebindPlayerIndex, _rebindSkillSlot, newKey);

            _isRebinding = false;
            _activeRebindBg = null;
            _activeRebindTxt = null;
            RefreshAllKeyLabels();
        }

        private void RefreshAllKeyLabels()
        {
            for (int i = 0; i < keybindSlots.Count; i++)
            {
                KeybindSlotRef item = keybindSlots[i];
                if (item.label == null) continue;

                Key key = item.actionType switch
                {
                    0 => KeybindingManager.GetMoveLeft(item.playerIndex),
                    1 => KeybindingManager.GetMoveRight(item.playerIndex),
                    _ => KeybindingManager.GetSkill(item.playerIndex, item.slot)
                };

                item.label.text = KeybindingManager.GetReadableKeyName(key);
                item.label.color = new Color(1f, 0.9f, 0.35f);
                if (item.background != null) item.background.color = new Color(0.16f, 0.22f, 0.32f, 1f);
            }
        }

        private void HandleReturnMenuClicked()
        {
            Time.timeScale = 1f;
            _pausedTimeScale = false;
            StageController stage = StageController.HasInstance
                ? StageController.Instance
                : StageController.EnsureRuntimeInstance(bootStartScreen: false);
            stage.ReturnToMenu();
        }
    }
}
