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
            FitContentFrameToRoot(transform as RectTransform, contentFrame);
            BindButtonEvents();

            if (GameModeManager.IsTutorial)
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
            if (setOptionBar != null)
            {
                setOptionBar.OptionSelected -= OnSetOptionSelected;
            }
            base.OnHide();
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
            else if (keyboard.digit2Key.wasPressedThisFrame) StartPvpMatch();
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
            if (rankButton != null) rankButton.onClick.AddListener(() => ButtonAudioManager.PlayClick());
            if (tutorialButton != null) tutorialButton.onClick.AddListener(() => { ButtonAudioManager.PlayMatchClick(); StartTutorialMatch(); });
            if (pveButton != null) pveButton.onClick.AddListener(() => { ButtonAudioManager.PlayMatchClick(); StartPveMatch(); });
            if (pvpButton != null) pvpButton.onClick.AddListener(() => { ButtonAudioManager.PlayMatchClick(); StartPvpMatch(); });
            if (settingButton != null) settingButton.onClick.AddListener(() => { ButtonAudioManager.PlayClick(); OpenSettings(); });
            if (helpButton != null) helpButton.onClick.AddListener(() => { ButtonAudioManager.PlayClick(); HelpHudButton.ToggleGuide(HelpGuideTab.Menu); });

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

        private void StartPvpMatch()
        {
            GameModeManager.CurrentMode = GameMode.PVP;
            LoadBattleMap(GetRandomBattleMap(pvpSceneNames));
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
