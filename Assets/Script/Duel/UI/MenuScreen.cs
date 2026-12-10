using AOG.Core.Assets;
using AOG.Core.PubSub;
using AOG.Core.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ZBase.Foundation.PubSub;

namespace AOG.Duel
{
    /// <summary>
    /// Màn hình Sảnh chính (Prefabs: Assets/Resources/UI/MenuScreen.prefab)
    /// chạy trên ngăn Screens của Core UIManager, thay thế toàn bộ SpriteRenderer MenuView cũ.
    /// </summary>
    public sealed class MenuScreen : BaseScreen
    {
        public const string ResourceKey = "UI/MenuScreen";

        [Header("Nền & Nhân vật (RenderTexture)")]
        [SerializeField] private RectTransform contentFrame;
        [SerializeField] private RectTransform patternContainer;
        [SerializeField] private float patternRotationSpeed = 2f;
        [SerializeField] private RawImage characterPreview;

        [Header("Bệ Đứng, Set & Icon Kỹ Năng")]
        [SerializeField] private CanvasSetOptionBar setOptionBar;
        [SerializeField] private Button[] pedestalSkillButtons;
        [SerializeField] private Image[] pedestalSkillIcons;
        [SerializeField] private TMP_Text bowNameText;
        [SerializeField] private TMP_Text bowRarityText;

        [Header("Các Nút Sảnh Chính")]
        [SerializeField] private Button bowButton;
        [SerializeField] private Button skillButton;
        [SerializeField] private Button skinButton;
        [SerializeField] private Button rankButton;
        [SerializeField] private Button tutorialButton;
        [SerializeField] private Button pveButton;
        [SerializeField] private Button pvpButton;
        [SerializeField] private Button settingButton;
        [SerializeField] private Button helpButton;

        [Header("Cấu hình Map")]
        [SerializeField] private string[] pveSceneNames = { "Map1", "Map2" };
        [SerializeField] private string[] pvpSceneNames = { "Map1", "Map2" };
        [SerializeField] private string tutorialSceneName = "Map1";

        private static string _lastPlayedMap = string.Empty;
        private static int _sameMapStreak;
        private bool _eventsBound;

        protected override void Awake()
        {
            base.Awake();
            BindButtonEvents();
        }

        public override void OnShow()
        {
            base.OnShow();
            ActiveInstance = this;
            FitContentFrameToRoot(transform as RectTransform, contentFrame);
            BindButtonEvents();

            if (GameModeManager.IsTutorial || GameModeManager.IsOnline)
            {
                GameModeManager.CurrentMode = GameMode.PVE;
            }

            LobbyCharacterStage.SetStageActive(true);
            if (characterPreview != null)
            {
                characterPreview.texture = LobbyCharacterStage.GetOrCreatePreviewTexture();
                characterPreview.color = Color.white;
            }

            var sub = WorldMessenger.Subscriber.Scope<LoadoutScope>();
            TrackSubscription(sub.Subscribe<BowChangedMessage>(msg => UpdateStandBowLabels(msg.Bow)));
            TrackSubscription(sub.Subscribe<ActiveSkillSetChangedMessage>((ActiveSkillSetChangedMessage _) => RefreshAllVisuals()));
            TrackSubscription(sub.Subscribe<SkillChangedMessage>((SkillChangedMessage _) => RefreshPedestalSkillIcons()));
            TrackSubscription(sub.Subscribe<LoadoutChangedMessage>((LoadoutChangedMessage _) => RefreshAllVisuals()));

            if (setOptionBar != null)
            {
                setOptionBar.OptionSelected -= OnSetOptionSelected;
                setOptionBar.OptionSelected += OnSetOptionSelected;
            }

            RefreshAllVisuals();
            MenuMusicManager.EnsurePlaying();
            HelpHudButton.NotifyContextChanged(HelpGuideTab.Menu);
        }

        public override void OnHide()
        {
            if (ActiveInstance == this) ActiveInstance = null;
            if (setOptionBar != null)
            {
                setOptionBar.OptionSelected -= OnSetOptionSelected;
            }
            base.OnHide();
        }

        /// <summary>Menu đang hiển thị (để popup PVP tra vị trí cụm nút chế độ và phủ lên đúng chỗ đó).</summary>
        public static MenuScreen ActiveInstance { get; private set; }

        private static readonly Vector3[] ModeCornerBuffer = new Vector3[4];

        /// <summary>Khung bao (toạ độ thế giới) của cụm 3 nút TIP / PVE / PVP.</summary>
        public bool TryGetModeButtonsBounds(out Bounds bounds)
        {
            bounds = default;
            bool has = false;
            foreach (Button btn in new[] { tutorialButton, pveButton, pvpButton })
            {
                RectTransform rt = btn != null ? btn.transform as RectTransform : null;
                if (rt == null || !rt.gameObject.activeInHierarchy) continue;

                rt.GetWorldCorners(ModeCornerBuffer);
                for (int i = 0; i < 4; i++)
                {
                    if (!has)
                    {
                        bounds = new Bounds(ModeCornerBuffer[i], Vector3.zero);
                        has = true;
                    }
                    else
                    {
                        bounds.Encapsulate(ModeCornerBuffer[i]);
                    }
                }
            }
            return has;
        }

        private void OnRectTransformDimensionsChange()
        {
            FitContentFrameToRoot(transform as RectTransform, contentFrame);
        }

        /// <summary>
        /// Co giãn đồng đều khung giao diện chuẩn 1920x1080 để không bao giờ bị cắt hoặc méo ở bất kỳ tỉ lệ màn hình nào.
        /// </summary>
        public static void FitContentFrameToRoot(RectTransform root, RectTransform frame)
        {
            if (root == null || frame == null) return;
            Vector2 size = root.rect.size;
            if (size.x <= 1f || size.y <= 1f) return;

            float scale = Mathf.Min(size.x / 1920f, size.y / 1080f);
            if (scale <= 0f) scale = 1f;
            frame.localScale = new Vector3(scale, scale, 1f);
        }

        private void Update()
        {
            if (patternContainer != null && !Mathf.Approximately(patternRotationSpeed, 0f))
            {
                patternContainer.Rotate(0f, 0f, patternRotationSpeed * Time.unscaledDeltaTime, Space.Self);
            }

            if (!IsShowing) return;
            HandleKeyboardShortcuts();
        }

        private void HandleKeyboardShortcuts()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (UIManager.HasInstance && (UIManager.Instance.IsAnyModalOpen || UIManager.Instance.WasClosedThisFrame))
            {
                return;
            }

            if (keyboard.digit1Key.wasPressedThisFrame) StartPveMatch();
            else if (keyboard.digit2Key.wasPressedThisFrame) OpenOnlineLobby();
            else if (keyboard.bKey.wasPressedThisFrame) OpenLoadout(LoadoutScreen.Tab.Bow, 0);
            else if (keyboard.kKey.wasPressedThisFrame) OpenLoadout(LoadoutScreen.Tab.Skill, 0);
            else if (keyboard.sKey.wasPressedThisFrame) CycleSkin();
        }

        private void BindButtonEvents()
        {
            if (_eventsBound) return;
            _eventsBound = true;

            if (skillButton != null) skillButton.onClick.AddListener(() => { ButtonAudioManager.PlayInventoryClick(); OpenLoadout(LoadoutScreen.Tab.Skill, 0); });
            if (bowButton != null) bowButton.onClick.AddListener(() => { ButtonAudioManager.PlayInventoryClick(); OpenLoadout(LoadoutScreen.Tab.Bow, 0); });
            if (skinButton != null) skinButton.onClick.AddListener(() => { ButtonAudioManager.PlayClick(); CycleSkin(); });
            if (rankButton != null) rankButton.onClick.AddListener(() => { ButtonAudioManager.PlayClick(); OpenInfo(); });
            if (tutorialButton != null) tutorialButton.onClick.AddListener(() => { ButtonAudioManager.PlayMatchClick(); StartTutorialMatch(); });
            if (pveButton != null) pveButton.onClick.AddListener(() => { ButtonAudioManager.PlayMatchClick(); StartPveMatch(); });
            if (pvpButton != null) pvpButton.onClick.AddListener(() => { ButtonAudioManager.PlayMatchClick(); OpenOnlineLobby(); });
            if (settingButton != null) settingButton.onClick.AddListener(() => { ButtonAudioManager.PlayClick(); OpenSettings(); });
            if (helpButton != null) helpButton.onClick.AddListener(() => { ButtonAudioManager.PlayClick(); HelpHudButton.ToggleGuide(HelpGuideTab.Menu); });

            ApplyButtonStyles();

            if (pedestalSkillButtons != null)
            {
                for (int i = 0; i < pedestalSkillButtons.Length; i++)
                {
                    int slotIdx = i;
                    if (pedestalSkillButtons[i] != null)
                    {
                        pedestalSkillButtons[i].onClick.AddListener(() =>
                        {
                            ButtonAudioManager.PlayInventoryClick();
                            OpenLoadout(LoadoutScreen.Tab.Skill, slotIdx);
                        });
                    }
                }
            }
        }

        private void OnSetOptionSelected(int index)
        {
            PlayerLoadoutManager.Instance?.SetActiveSkillSet(index);
        }

        private void RefreshAllVisuals()
        {
            PlayerLoadoutManager mgr = PlayerLoadoutManager.Instance;
            if (mgr != null && setOptionBar != null)
            {
                setOptionBar.Select(mgr.ActiveSkillSet, notify: false);
            }

            RefreshPedestalSkillIcons();
            UpdateStandBowLabels(mgr != null ? mgr.EquippedBow : null);
            if (LobbyCharacterStage.HasInstance) LobbyCharacterStage.Instance.RefreshAppearance();
        }

        private void RefreshPedestalSkillIcons()
        {
            if (pedestalSkillIcons == null) return;

            PlayerLoadoutManager mgr = PlayerLoadoutManager.Instance;
            for (int i = 0; i < pedestalSkillIcons.Length; i++)
            {
                Image img = pedestalSkillIcons[i];
                if (img == null) continue;

                SkillData skill = mgr != null ? mgr.GetEquippedSkill(i) : null;
                if (skill != null && skill.Icon != null)
                {
                    img.sprite = skill.Icon;
                    img.preserveAspect = true;
                    img.enabled = true;
                }
                else
                {
                    img.sprite = null;
                    img.enabled = false;
                }
            }
        }

        private void UpdateStandBowLabels(BowData bow)
        {
            if (bow == null)
            {
                PlayerLoadoutManager mgr = PlayerLoadoutManager.Instance;
                bow = mgr != null ? mgr.EquippedBow : null;
                if (bow == null)
                {
                    LoadoutDatabase db = AssetLoader.Load<LoadoutDatabase>("LoadoutDatabase");
                    if (db != null && db.Bows != null && db.Bows.Count > 0) bow = db.Bows[0];
                }
            }
            if (bow == null) return;

            var visual = LoadoutScreen.GetRarityVisual(bow.Rarity);
            if (bowNameText != null) bowNameText.text = bow.DisplayName;
            if (bowRarityText != null)
            {
                bowRarityText.text = visual.label;
                bowRarityText.color = visual.color;
            }
        }

        private static void CycleSkin()
        {
            CharacterSkinManager skinMgr = CharacterSkinManager.Instance;
            if (skinMgr != null)
            {
                skinMgr.NextSkin();
            }
        }

        private static void OpenSettings()
        {
            WorldMessenger.Publisher.Scope<UIScope>()
                .Publish(new ShowModalMessage(PauseHudButton.SettingsModalResourceKey, false), logger: WorldMessenger.QuietLogger);
        }

        private const float MenuLabelFontSize = 60f;
        private const float MenuLabelMinFontSize = 30f;
        private const float MenuLabelOutlineWidth = 0.3f;

        // Vùng chữ căn trái trong nút 324x108: bắt đầu cách mép trái 36, chừa chỗ cho biểu tượng bên phải.
        private static readonly Vector2 MenuLabelPosition = new Vector2(-126f, 0f);
        private static readonly Vector2 MenuLabelSize = new Vector2(176f, 84f);

        private static TMP_FontAsset _chunkyFont;
        private static bool _chunkyFontResolved;

        /// <summary>
        /// Font dày cho chữ nút. Muốn đổi font: thả file .ttf/.otf vào Assets/Resources/Fonts/ và đặt tên ButtonFont.
        /// Không có file đó thì dùng font mặc định nhưng tăng độ dày nét chữ.
        /// </summary>
        private static TMP_FontAsset ResolveChunkyFont()
        {
            if (_chunkyFontResolved) return _chunkyFont;
            _chunkyFontResolved = true;

            Font source = Resources.Load<Font>("Fonts/ButtonFont");
            if (source != null)
            {
                _chunkyFont = TMP_FontAsset.CreateFontAsset(source);
            }
            return _chunkyFont;
        }

        /// <summary>
        /// Thống nhất chữ của MỌI nút Menu về một kiểu: cùng font, cùng cỡ, chữ trắng đậm viền đen.
        /// Trước đây SKIN/SKILL/BOW/PVE/PVP là ảnh PNG dán sẵn (SKIN còn bị vỡ nét), còn INFO/TIP là chữ TMP nên mỗi nút một vẻ.
        /// </summary>
        private void ApplyButtonStyles()
        {
            TMP_Text styleSource = null;
            if (tutorialButton != null) styleSource = tutorialButton.GetComponentInChildren<TMP_Text>(true);
            if (styleSource == null && rankButton != null) styleSource = rankButton.GetComponentInChildren<TMP_Text>(true);

            // Nút có biểu tượng bên phải (SKIN/SKILL/BOW/INFO): chữ căn trái. Cụm TIP/PVE/PVP không có biểu tượng: chữ căn giữa.
            ApplyUnifiedMenuLabel(skinButton, "SKIN", styleSource, centered: false);
            ApplyUnifiedMenuLabel(skillButton, "SKILL", styleSource, centered: false);
            ApplyUnifiedMenuLabel(bowButton, "BOW", styleSource, centered: false);
            ApplyUnifiedMenuLabel(rankButton, "INFO", styleSource, centered: false);
            ApplyUnifiedMenuLabel(tutorialButton, "TIP", styleSource, centered: true);
            ApplyUnifiedMenuLabel(pveButton, "PVE", styleSource, centered: true);
            ApplyUnifiedMenuLabel(pvpButton, "PVP", styleSource, centered: true);
            RoundIconButton.Apply(helpButton, 96f, 1.12f);
            RoundIconButton.Apply(settingButton, 96f, 1.12f);
            ApplyHelpButtonStyle(helpButton);
        }

        private static void ApplyUnifiedMenuLabel(Button btn, string label, TMP_Text styleSource, bool centered)
        {
            if (btn == null) return;

            TMP_Text tmp = btn.GetComponentInChildren<TMP_Text>(true);
            if (tmp == null)
            {
                tmp = CreateLabelInPlaceOfSprite(btn, styleSource);
                if (tmp == null) return;
            }

            // Font dày riêng cho nút (nếu có); đổi font phải đi kèm chất liệu của chính font đó.
            TMP_FontAsset chunky = ResolveChunkyFont();
            if (chunky != null && tmp.font != chunky) tmp.font = chunky;

            // Nhãn căn trái dùng chung một vùng (thẳng hàng với nhau); nhãn căn giữa nằm giữa nút.
            RectTransform labelRect = tmp.rectTransform;
            labelRect.anchorMin = new Vector2(0.5f, 0.5f);
            labelRect.anchorMax = new Vector2(0.5f, 0.5f);
            if (centered)
            {
                labelRect.pivot = new Vector2(0.5f, 0.5f);
                labelRect.anchoredPosition = Vector2.zero;
                labelRect.sizeDelta = new Vector2(240f, MenuLabelSize.y);
            }
            else
            {
                labelRect.pivot = new Vector2(0f, 0.5f);
                labelRect.anchoredPosition = MenuLabelPosition;
                labelRect.sizeDelta = MenuLabelSize;
            }

            tmp.text = label;
            tmp.color = Color.white;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = centered ? TextAlignmentOptions.Midline : TextAlignmentOptions.MidlineLeft;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = MenuLabelMinFontSize;
            tmp.fontSizeMax = MenuLabelFontSize;
            tmp.fontSize = MenuLabelFontSize;
            tmp.raycastTarget = false;

            // Mỗi nút dùng bản sao chất liệu riêng (fontMaterial) để chỉnh viền mà không ảnh hưởng chữ khác.
            // Không có font dày riêng thì làm nét chữ "béo" hơn bằng FaceDilate.
            Material mat = tmp.fontMaterial;
            if (mat != null)
            {
                mat.EnableKeyword("OUTLINE_ON");
                mat.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
                mat.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, MenuLabelOutlineWidth);
                mat.SetFloat(ShaderUtilities.ID_FaceDilate, chunky != null ? 0.12f : 0.24f);
            }
            tmp.UpdateMeshPadding();
        }

        /// <summary>Ẩn ảnh chữ PNG cũ của nút và tạo chữ TMP đúng vị trí đó.</summary>
        private static TMP_Text CreateLabelInPlaceOfSprite(Button btn, TMP_Text styleSource)
        {
            Image spriteLabel = null;
            foreach (Image img in btn.GetComponentsInChildren<Image>(true))
            {
                if (img != null && img.gameObject != btn.gameObject && img.gameObject.name == "Text")
                {
                    spriteLabel = img;
                    break;
                }
            }

            var go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(spriteLabel != null ? spriteLabel.transform.parent : btn.transform, false);
            RectTransform rt = go.GetComponent<RectTransform>();

            if (spriteLabel != null)
            {
                RectTransform src = spriteLabel.rectTransform;
                go.transform.SetSiblingIndex(src.GetSiblingIndex() + 1);
                rt.anchorMin = src.anchorMin;
                rt.anchorMax = src.anchorMax;
                rt.pivot = src.pivot;
                rt.anchoredPosition = src.anchoredPosition;
                rt.sizeDelta = new Vector2(Mathf.Max(src.sizeDelta.x, 210f), 84f);
                spriteLabel.enabled = false;
            }
            else
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }

            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (styleSource != null)
            {
                tmp.font = styleSource.font;
                tmp.fontSharedMaterial = styleSource.fontSharedMaterial;
            }
            else if (TMP_Settings.defaultFontAsset != null)
            {
                tmp.font = TMP_Settings.defaultFontAsset;
            }
            return tmp;
        }

        public static void ApplyHelpButtonStyle(Button btn)
        {
            if (btn == null) return;
            TMP_Text tmp = btn.GetComponentInChildren<TMP_Text>(true);
            if (tmp == null) return;

            tmp.text = "?";
            tmp.color = Color.white;
            tmp.fontStyle = FontStyles.Bold;
            tmp.fontSize = 54f;

            Material mat = tmp.fontMaterial;
            if (mat != null)
            {
                mat.EnableKeyword("OUTLINE_ON");
                mat.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
                mat.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0.76f, 0.06f, 0.08f, 1f));
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.34f);
                mat.SetFloat(ShaderUtilities.ID_FaceDilate, 0.14f);
            }
            tmp.UpdateMeshPadding();
        }

        private static void OpenInfo()
        {
            WorldMessenger.Publisher.Scope<UIScope>().Publish(
                new ShowScreenMessage(InfoScreen.ResourceKey, null, playAnimation: false, loadAsync: false),
                logger: WorldMessenger.QuietLogger);
        }

        private static void OpenLoadout(LoadoutScreen.Tab tab, int targetSlot)
        {
            WorldMessenger.Publisher.Scope<UIScope>().Publish(
                new ShowScreenMessage(LoadoutScreen.ResourceKey, new LoadoutScreen.Data(tab, targetSlot), playAnimation: false, loadAsync: false),
                logger: WorldMessenger.QuietLogger);
        }

        private void StartPveMatch()
        {
            GameModeManager.CurrentMode = GameMode.PVE;
            LoadBattleMap(GetRandomBattleMap(pveSceneNames));
        }

        // Nút PVP mở popup ngay trên Menu: LOCAL (1 máy) hoặc ONLINE (2 máy).
        private static void OpenOnlineLobby()
        {
            WorldMessenger.Publisher.Scope<UIScope>()
                .Publish(new ShowModalMessage(PvpModal.ResourceKey, null, false, backdropAlpha: 0f), logger: WorldMessenger.QuietLogger);
        }

        /// <summary>PVP 2 người cùng một máy (chế độ cũ).</summary>
        public static void StartLocalPvpMatch()
        {
            GameModeManager.CurrentMode = GameMode.PVP;
            LoadBattleMap(GetRandomBattleMap(new[] { "Map1", "Map2" }));
        }

        private void StartTutorialMatch()
        {
            GameModeManager.CurrentMode = GameMode.Tutorial;
            string map = string.IsNullOrEmpty(tutorialSceneName) ? "Map1" : tutorialSceneName;
            LoadBattleMap(map);
        }

        private static void LoadBattleMap(string sceneName)
        {
            StageController stage = StageController.HasInstance
                ? StageController.Instance
                : StageController.EnsureRuntimeInstance(bootStartScreen: false);
            stage.EnterMatch(sceneName);
        }

        private static string GetRandomBattleMap(string[] pool)
        {
            if (pool == null || pool.Length == 0) pool = new[] { "Map1", "Map2" };
            if (pool.Length == 1) return pool[0];

            string chosen;
            if (pool.Length == 2)
            {
                if (_sameMapStreak >= 2 && !string.IsNullOrEmpty(_lastPlayedMap))
                {
                    chosen = (_lastPlayedMap == pool[0]) ? pool[1] : pool[0];
                }
                else
                {
                    chosen = (Random.value < 0.5f) ? pool[0] : pool[1];
                }

                if (chosen == _lastPlayedMap) _sameMapStreak++;
                else
                {
                    _lastPlayedMap = chosen;
                    _sameMapStreak = 1;
                }
                return chosen;
            }

            return pool[Random.Range(0, pool.Length)];
        }
    }
}
