using System;
using System.Collections.Generic;
using AOG.Core.FirebaseService;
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

        [Header("Cloud Save (Firestore)")]
        [SerializeField] private Button saveCloudButton;
        [SerializeField] private Button loadCloudButton;
        [SerializeField] private Button googleLinkButton;
        [SerializeField] private TMP_Text accountStatusText;
        [SerializeField] private TMP_Text saveCloudStatusText;

        private Coroutine _cloudFeedbackRoutine;
        private Coroutine _googleFeedbackRoutine;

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
            Screen.fullScreen = true;
        }

        protected override void Awake()
        {
            base.Awake();
            EnsureCloudSaveRow();
            RoundIconButton.Apply(closeButton, 64f, 1.4f, RoundIconButton.CloseRed);
            BindEvents();
        }

        public override void OnInitialize(object data)
        {
            _isInMatchMode = data is bool inMatch && inMatch;

            // Tài khoản Google và Lưu/Tải Cloud chỉ dành cho Menu; trong trận không hiện để khỏi bấm nhầm.
            if (audioTabContent != null)
            {
                Transform accountRow = audioTabContent.transform.Find("GoogleAccount_Row");
                Transform cloudRow = audioTabContent.transform.Find("CloudSave_Row");
                if (accountRow != null) accountRow.gameObject.SetActive(!_isInMatchMode);
                if (cloudRow != null) cloudRow.gameObject.SetActive(!_isInMatchMode);
            }
            if (matchFooterGroup != null)
            {
                matchFooterGroup.SetActive(_isInMatchMode);
            }
        }

        public override void OnShow()
        {
            base.OnShow();
            // PVP Online: không được đóng băng thời gian vì đối thủ vẫn đang chơi.
            if (_isInMatchMode && !GameModeManager.IsOnline)
            {
                Time.timeScale = 0f;
                _pausedTimeScale = true;
            }

            SyncUiFromPrefs();
            RefreshCloudStatusLabel();
            SelectTab(_currentTab);

            FirebaseGameService.OnCloudDataUpdated -= RefreshGoogleAccountRow;
            FirebaseGameService.OnCloudDataUpdated += RefreshGoogleAccountRow;
        }

        public override void OnHide()
        {
            FirebaseGameService.OnCloudDataUpdated -= RefreshGoogleAccountRow;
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

            if (p2ModeButton != null) p2ModeButton.onClick.AddListener(CycleP2Mode);
            if (resetKeysButton != null) resetKeysButton.onClick.AddListener(HandleResetKeys);
            if (saveCloudButton != null) saveCloudButton.onClick.AddListener(HandleSaveCloudClicked);
            if (loadCloudButton != null) loadCloudButton.onClick.AddListener(HandleLoadCloudClicked);
            if (googleLinkButton != null) googleLinkButton.onClick.AddListener(HandleGoogleLinkClicked);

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

            if (fullscreenToggle != null && fullscreenToggle.transform.parent != null)
            {
                fullscreenToggle.transform.parent.gameObject.SetActive(false);
            }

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

        private void EnsureCloudSaveRow()
        {
            if (saveCloudButton != null || audioTabContent == null) return;

            TMP_FontAsset sharedFont = masterPercentText != null ? masterPercentText.font : (audioTabText != null ? audioTabText.font : null);

            // Hang tai khoan Google / Anonymous
            GameObject authRowObj = new GameObject("GoogleAccount_Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            authRowObj.transform.SetParent(audioTabContent.transform, false);
            var authLe = authRowObj.GetComponent<LayoutElement>();
            authLe.preferredHeight = 50f;
            authLe.minHeight = 44f;

            var authHlg = authRowObj.GetComponent<HorizontalLayoutGroup>();
            authHlg.childAlignment = TextAnchor.MiddleLeft;
            authHlg.spacing = 12f;
            authHlg.padding = new RectOffset(10, 10, 0, 0);
            authHlg.childForceExpandWidth = false;
            authHlg.childForceExpandHeight = true;
            authHlg.childControlWidth = true;
            authHlg.childControlHeight = true;

            GameObject authLblObj = new GameObject("AccountStatusText", typeof(RectTransform), typeof(LayoutElement));
            authLblObj.transform.SetParent(authRowObj.transform, false);
            authLblObj.GetComponent<LayoutElement>().flexibleWidth = 1f;
            accountStatusText = authLblObj.AddComponent<TextMeshProUGUI>();
            if (sharedFont != null) accountStatusText.font = sharedFont;
            accountStatusText.fontSize = 20f;
            accountStatusText.alignment = TextAlignmentOptions.MidlineLeft;
            accountStatusText.color = new Color(0.88f, 0.94f, 1f);

            googleLinkButton = CreateStyledButton(
                authRowObj.transform,
                "GoogleLinkBtn",
                "Continue with Google",
                bgColor: Color.white,
                borderColor: new Color(0.70f, 0.76f, 0.85f, 1f),
                textColor: new Color(0.12f, 0.14f, 0.17f, 1f),
                sharedFont: sharedFont,
                minWidth: 285f,
                flexibleWidth: 0f,
                minFontSize: 14f,
                maxFontSize: 18f,
                withGoogleBadge: true);

            // Hang 2 nut Luu / Tai Cloud dan deu 2 ben
            GameObject rowObj = new GameObject("CloudSave_Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            rowObj.transform.SetParent(audioTabContent.transform, false);

            var le = rowObj.GetComponent<LayoutElement>();
            le.preferredHeight = 54f;
            le.minHeight = 48f;

            var hlg = rowObj.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 24f;
            hlg.padding = new RectOffset(10, 10, 0, 0);
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;

            saveCloudStatusText = null;

            saveCloudButton = CreateStyledButton(
                rowObj.transform,
                "SaveCloudBtn",
                "LƯU CLOUD",
                bgColor: new Color(0.12f, 0.54f, 0.30f, 1f),
                borderColor: new Color(0.32f, 0.84f, 0.52f, 0.95f),
                textColor: Color.white,
                sharedFont: sharedFont,
                minWidth: 160f,
                flexibleWidth: 1f,
                minFontSize: 16f,
                maxFontSize: 21f,
                withGoogleBadge: false);

            loadCloudButton = CreateStyledButton(
                rowObj.transform,
                "LoadCloudBtn",
                "TẢI CLOUD",
                bgColor: new Color(0.12f, 0.42f, 0.78f, 1f),
                borderColor: new Color(0.38f, 0.68f, 0.98f, 0.95f),
                textColor: Color.white,
                sharedFont: sharedFont,
                minWidth: 160f,
                flexibleWidth: 1f,
                minFontSize: 16f,
                maxFontSize: 21f,
                withGoogleBadge: false);
        }

        private Button CreateStyledButton(
            Transform parent,
            string objName,
            string labelText,
            Color bgColor,
            Color borderColor,
            Color textColor,
            TMP_FontAsset sharedFont,
            float minWidth,
            float flexibleWidth,
            float minFontSize,
            float maxFontSize,
            bool withGoogleBadge)
        {
            GameObject obj = new GameObject(objName, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            obj.transform.SetParent(parent, false);

            var btnLe = obj.GetComponent<LayoutElement>();
            btnLe.flexibleWidth = flexibleWidth;
            btnLe.preferredWidth = flexibleWidth > 0f ? 0f : minWidth;
            btnLe.minWidth = minWidth;

            Image bgImg = obj.GetComponent<Image>();
            Sprite roundedSprite = resetKeysButton != null && resetKeysButton.targetGraphic is Image resetImg
                ? resetImg.sprite
                : null;
            if (roundedSprite != null)
            {
                bgImg.sprite = roundedSprite;
                bgImg.type = Image.Type.Sliced;
            }
            bgImg.color = bgColor;

            Outline border = obj.AddComponent<Outline>();
            border.effectColor = borderColor;
            border.effectDistance = new Vector2(1.8f, -1.8f);

            Button button = obj.GetComponent<Button>();
            button.targetGraphic = bgImg;
            ColorBlock cb = button.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(0.92f, 0.95f, 1f, 1f);
            cb.pressedColor = new Color(0.76f, 0.80f, 0.86f, 1f);
            cb.selectedColor = Color.white;
            button.colors = cb;

            float leftPad = 12f;
            if (withGoogleBadge)
            {
                GameObject badgeObj = new GameObject("GoogleBadge", typeof(RectTransform), typeof(Image));
                badgeObj.transform.SetParent(obj.transform, false);
                RectTransform badgeRt = badgeObj.GetComponent<RectTransform>();
                badgeRt.anchorMin = new Vector2(0f, 0.5f);
                badgeRt.anchorMax = new Vector2(0f, 0.5f);
                badgeRt.pivot = new Vector2(0f, 0.5f);
                badgeRt.anchoredPosition = new Vector2(10f, 0f);
                badgeRt.sizeDelta = new Vector2(28f, 28f);

                Image badgeImg = badgeObj.GetComponent<Image>();
                if (roundedSprite != null)
                {
                    badgeImg.sprite = roundedSprite;
                    badgeImg.type = Image.Type.Sliced;
                }
                badgeImg.color = new Color(0.10f, 0.45f, 0.91f, 1f);
                badgeImg.raycastTarget = false;

                GameObject gObj = new GameObject("G", typeof(RectTransform));
                gObj.transform.SetParent(badgeRt, false);
                RectTransform gRt = gObj.GetComponent<RectTransform>();
                gRt.anchorMin = Vector2.zero;
                gRt.anchorMax = Vector2.one;
                gRt.offsetMin = Vector2.zero;
                gRt.offsetMax = Vector2.zero;

                var gTxt = gObj.AddComponent<TextMeshProUGUI>();
                if (sharedFont != null) gTxt.font = sharedFont;
                gTxt.text = "G";
                gTxt.fontSize = 18f;
                gTxt.fontStyle = FontStyles.Bold;
                gTxt.alignment = TextAlignmentOptions.Center;
                gTxt.color = Color.white;
                gTxt.raycastTarget = false;

                leftPad = 44f;
            }

            GameObject txtObj = new GameObject("Text", typeof(RectTransform));
            txtObj.transform.SetParent(obj.transform, false);
            RectTransform rt = txtObj.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(leftPad, 2f);
            rt.offsetMax = new Vector2(-12f, -2f);

            var txt = txtObj.AddComponent<TextMeshProUGUI>();
            if (sharedFont != null) txt.font = sharedFont;
            txt.enableAutoSizing = true;
            txt.fontSizeMin = minFontSize;
            txt.fontSizeMax = maxFontSize;
            txt.fontSize = maxFontSize;
            txt.fontStyle = FontStyles.Bold;
            txt.textWrappingMode = TextWrappingModes.NoWrap;
            txt.overflowMode = TextOverflowModes.Ellipsis;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = textColor;
            txt.raycastTarget = false;
            txt.text = labelText;
            return button;
        }

        private void RefreshCloudStatusLabel(string customMessage = null)
        {
            if (_cloudFeedbackRoutine != null)
            {
                StopCoroutine(_cloudFeedbackRoutine);
                _cloudFeedbackRoutine = null;
            }
            if (_googleFeedbackRoutine != null)
            {
                StopCoroutine(_googleFeedbackRoutine);
                _googleFeedbackRoutine = null;
            }

            SetButtonLabel(saveCloudButton, "LƯU CLOUD");
            SetButtonLabel(loadCloudButton, "TẢI CLOUD");
            RefreshGoogleAccountRow();
        }

        private void RefreshGoogleAccountRow()
        {
            bool linked = FirebaseGameService.HasInstance && FirebaseGameService.Instance.IsGoogleLinked;
            string email = FirebaseGameService.HasInstance ? FirebaseGameService.Instance.GoogleEmail : string.Empty;

            if (accountStatusText != null)
            {
                if (!FirebaseGameService.HasInstance || !FirebaseGameService.Instance.HasSignedIn)
                {
                    accountStatusText.text = "Tài khoản: Đang kết nối...";
                    accountStatusText.color = new Color(0.85f, 0.9f, 1f);
                }
                else if (linked)
                {
                    accountStatusText.text = string.IsNullOrEmpty(email) ? "Google: Đã liên kết" : $"Google: {email}";
                    accountStatusText.color = new Color(0.45f, 0.95f, 0.55f);
                }
                else
                {
                    accountStatusText.text = "Tài khoản: Khách (Anonymous)";
                    accountStatusText.color = new Color(1f, 0.86f, 0.45f);
                }
            }

            SetButtonLabel(googleLinkButton, linked ? "Đổi Google" : "Continue with Google");
        }

        private void HandleGoogleLinkClicked()
        {
            ButtonAudioManager.PlayClick();
            if (!FirebaseGameService.HasInstance)
            {
                if (accountStatusText != null) accountStatusText.text = "Firebase chưa sẵn sàng.";
                return;
            }

            if (googleLinkButton != null) googleLinkButton.interactable = false;
            SetButtonLabel(googleLinkButton, "ĐANG KẾT NỐI...");

            bool switchAccount = FirebaseGameService.Instance.IsGoogleLinked;
            FirebaseGameService.Instance.ContinueWithGoogle(switchAccount, (success, message) =>
            {
                if (this == null) return;
                if (googleLinkButton != null) googleLinkButton.interactable = true;
                string currentLabel = FirebaseGameService.Instance.IsGoogleLinked ? "Đổi Google" : "Continue with Google";
                SetButtonLabel(googleLinkButton, currentLabel);

                if (accountStatusText != null && !string.IsNullOrEmpty(message))
                {
                    accountStatusText.text = message;
                    accountStatusText.color = success ? new Color(0.45f, 0.95f, 0.55f) : new Color(1f, 0.82f, 0.35f);
                }

                if (_googleFeedbackRoutine != null) StopCoroutine(_googleFeedbackRoutine);
                if (isActiveAndEnabled)
                {
                    _googleFeedbackRoutine = StartCoroutine(RestoreGoogleLabelAfterDelay(currentLabel, 3.5f));
                }
            });
        }

        private System.Collections.IEnumerator RestoreGoogleLabelAfterDelay(string restoreLabel, float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            RefreshGoogleAccountRow();
            _googleFeedbackRoutine = null;
        }

        private void ShowCloudButtonFeedback(Button targetBtn, string statusText, string restoreLabel, float restoreDelay = 2f)
        {
            SetButtonLabel(targetBtn, statusText);
            if (restoreDelay <= 0f || !isActiveAndEnabled) return;

            if (_cloudFeedbackRoutine != null) StopCoroutine(_cloudFeedbackRoutine);
            _cloudFeedbackRoutine = StartCoroutine(RestoreCloudLabelAfterDelay(targetBtn, restoreLabel, restoreDelay));
        }

        private System.Collections.IEnumerator RestoreCloudLabelAfterDelay(Button targetBtn, string restoreLabel, float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            SetButtonLabel(targetBtn, restoreLabel);
            _cloudFeedbackRoutine = null;
        }

        private static void SetButtonLabel(Button btn, string label)
        {
            if (btn == null) return;
            Transform labelT = btn.transform.Find("Text");
            TMP_Text tmp = labelT != null ? labelT.GetComponent<TMP_Text>() : btn.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null) tmp.text = label;
        }

        private void HandleSaveCloudClicked()
        {
            ButtonAudioManager.PlayClick();
            if (!FirebaseGameService.HasInstance)
            {
                ShowCloudButtonFeedback(saveCloudButton, "CHƯA SẴN SÀNG", "LƯU CLOUD");
                return;
            }

            SetCloudButtonsInteractable(false);
            ShowCloudButtonFeedback(saveCloudButton, "ĐANG LƯU...", "LƯU CLOUD", 0f);

            FirebaseGameService.Instance.SaveProfileToCloud((success, _) =>
            {
                if (this == null) return;
                SetCloudButtonsInteractable(true);
                ShowCloudButtonFeedback(saveCloudButton, success ? "ĐÃ LƯU CLOUD!" : "LỖI LƯU CLOUD", "LƯU CLOUD");
            });
        }

        private void HandleLoadCloudClicked()
        {
            ButtonAudioManager.PlayClick();
            if (!FirebaseGameService.HasInstance)
            {
                ShowCloudButtonFeedback(loadCloudButton, "CHƯA SẴN SÀNG", "TẢI CLOUD");
                return;
            }

            SetCloudButtonsInteractable(false);
            ShowCloudButtonFeedback(loadCloudButton, "ĐANG TẢI...", "TẢI CLOUD", 0f);

            FirebaseGameService.Instance.LoadProfileFromCloud((success, msg) =>
            {
                if (this == null) return;
                SetCloudButtonsInteractable(true);
                string failLabel = !string.IsNullOrEmpty(msg) && msg.Contains("Chua co")
                    ? "CHƯA CÓ BẢN LƯU"
                    : "LỖI TẢI CLOUD";
                ShowCloudButtonFeedback(loadCloudButton, success ? "ĐÃ TẢI CLOUD!" : failLabel, "TẢI CLOUD");
            });
        }

        private void SetCloudButtonsInteractable(bool interactable)
        {
            if (saveCloudButton != null) saveCloudButton.interactable = interactable;
            if (loadCloudButton != null) loadCloudButton.interactable = interactable;
        }
    }
}
