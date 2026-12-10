using System.Collections.Generic;
using System.Linq;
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
    /// Màn hình Kho Kỹ năng & Cung (Prefabs: Assets/Resources/UI/LoadoutScreen.prefab)
    /// chạy trên ngăn Screens của Core UIManager. Dùng ScrollRect + GridLayoutGroup chuẩn Unity UI.
    /// </summary>
    public sealed class LoadoutScreen : BaseScreen
    {
        public const string ResourceKey = "UI/LoadoutScreen";

        public enum Tab
        {
            Skill = 0,
            Bow = 1
        }

        public sealed class Data
        {
            public Tab InitialTab { get; }
            public int TargetSlot { get; }

            public Data(Tab tab, int targetSlot = 0)
            {
                InitialTab = tab;
                TargetSlot = Mathf.Clamp(targetSlot, 0, 4);
            }
        }

        [Header("Dữ Liệu & Nền")]
        [SerializeField] private RectTransform contentFrame;
        [SerializeField] private LoadoutDatabase database;
        [SerializeField] private RectTransform patternContainer;
        [SerializeField] private float patternRotationSpeed = 2f;

        [Header("Nút Điều Hướng")]
        [SerializeField] private Button backButton;
        [SerializeField] private Button helpButton;

        [Header("Tab Kỹ Năng (Trái)")]
        [SerializeField] private GameObject loadedSkillPanelRoot;
        [SerializeField] private CanvasSetOptionBar skillSetOptionBar;
        [SerializeField] private CanvasSkillCardSlot[] equippedSkillSlots;
        [SerializeField] private CanvasSkillCardSlot selectPlaceSlot;

        [Header("Tab Cung (Trái)")]
        [SerializeField] private GameObject bowStandRoot;
        [SerializeField] private CanvasSetOptionBar bowSetOptionBar;
        [SerializeField] private RawImage characterPreview;
        [SerializeField] private CanvasSkillCardSlot equippedBowSlot;
        [SerializeField] private TMP_Text bowNameText;
        [SerializeField] private TMP_Text bowRarityText;
        [SerializeField] private TMP_Text damageValueText;
        [SerializeField] private TMP_Text drawSpeedValueText;
        [SerializeField] private TMP_Text arrowSpeedValueText;
        [SerializeField] private TMP_Text abilityNameText;

        [Header("Lưới Bộ Sưu Tập (Phải - ScrollRect)")]
        [SerializeField] private CanvasSetOptionBar switchTabOptionBar;
        [SerializeField] private Button ascDecButton;
        [SerializeField] private TMP_Text ascDecLabel;
        [SerializeField] private ScrollRect gridScrollRect;
        [SerializeField] private RectTransform gridContent;
        [SerializeField] private CanvasSkillCardSlot gridSlotTemplate;

        [Header("Bảng Chi Tiết Kỹ Năng (SkillDetail)")]
        [SerializeField] private GameObject skillDetailRoot;
        [SerializeField] private CanvasSkillCardSlot detailSkillSlot;
        [SerializeField] private TMP_Text detailRarityText;
        [SerializeField] private TMP_Text detailNameText;
        [SerializeField] private TMP_Text detailCooldownValueText;
        [SerializeField] private TMP_Text detailCategoryText;
        [SerializeField] private TMP_Text detailTypeText;
        [SerializeField] private TMP_Text detailDescriptionText;
        [SerializeField] private Button detailCloseButton;

        private const float DoubleClickThreshold = 0.35f;

        private readonly List<CanvasSkillCardSlot> _gridSlots = new();
        private Tab _currentTab = Tab.Skill;
        private int _selectedSlotIndex;
        private SkillData _stagedSkill;
        private bool _isAscending = true;
        private bool _eventsBound;

        private float _lastGridClickTime;
        private CanvasSkillCardSlot _lastClickedGridSlot;
        private float _lastLoadedClickTime;
        private int _lastLoadedClickIndex = -1;

        /// <summary>Màn Loadout đang hiển thị (để lớp hướng dẫn tra vị trí các thành phần thật).</summary>
        public static LoadoutScreen ActiveInstance { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            ResolveDatabase();
            CollectInitialGridSlots();
            RoundIconButton.Apply(helpButton, 96f, 1.12f);
            RoundIconButton.Apply(detailCloseButton, 64f, 1.4f, RoundIconButton.CloseRed);
            BindEvents();
        }

        public override void OnHide()
        {
            if (ActiveInstance == this) ActiveInstance = null;
            base.OnHide();
        }

        protected override void OnDestroy()
        {
            if (ActiveInstance == this) ActiveInstance = null;
            base.OnDestroy();
        }

        /// <summary>
        /// Trả về khung bao (toạ độ thế giới) của thành phần thật trên màn hình mà bước hướng dẫn muốn chỉ vào.
        /// Trả về false nếu thành phần đó chưa có / đang ẩn (ví dụ tab Cung đang đóng).
        /// </summary>
        public bool TryGetHelpTargetBounds(HelpPointerTarget target, out Bounds bounds)
        {
            bounds = default;
            bool has = false;

            switch (target)
            {
                case HelpPointerTarget.TabBar:
                    AddBounds(switchTabOptionBar != null ? switchTabOptionBar.transform as RectTransform : null, ref bounds, ref has);
                    break;

                case HelpPointerTarget.GridArea:
                    AddBounds(gridScrollRect != null ? gridScrollRect.transform as RectTransform : null, ref bounds, ref has);
                    break;

                case HelpPointerTarget.GridFirstSlot:
                    if (gridContent != null)
                    {
                        for (int i = 0; i < gridContent.childCount; i++)
                        {
                            Transform child = gridContent.GetChild(i);
                            if (!child.gameObject.activeInHierarchy) continue;
                            if (gridSlotTemplate != null && child == gridSlotTemplate.transform) continue;
                            AddBounds(child as RectTransform, ref bounds, ref has);
                            break;
                        }
                    }
                    if (!has) AddBounds(gridScrollRect != null ? gridScrollRect.transform as RectTransform : null, ref bounds, ref has);
                    break;

                case HelpPointerTarget.SelectPlaceSlot:
                    AddBounds(selectPlaceSlot != null ? selectPlaceSlot.transform as RectTransform : null, ref bounds, ref has);
                    break;

                case HelpPointerTarget.EquippedSkillSlots:
                    if (equippedSkillSlots != null)
                    {
                        foreach (CanvasSkillCardSlot slot in equippedSkillSlots)
                        {
                            if (slot != null) AddBounds(slot.transform as RectTransform, ref bounds, ref has);
                        }
                    }
                    break;

                case HelpPointerTarget.SkillSetBar:
                    AddBounds(skillSetOptionBar != null ? skillSetOptionBar.transform as RectTransform : null, ref bounds, ref has);
                    break;

                case HelpPointerTarget.BowPreview:
                    AddBounds(characterPreview != null ? characterPreview.transform as RectTransform : null, ref bounds, ref has);
                    break;

                case HelpPointerTarget.BowSlot:
                    AddBounds(equippedBowSlot != null ? equippedBowSlot.transform as RectTransform : null, ref bounds, ref has);
                    break;

                case HelpPointerTarget.BackButton:
                    AddBounds(backButton != null ? backButton.transform as RectTransform : null, ref bounds, ref has);
                    break;
            }

            return has;
        }

        private static readonly Vector3[] WorldCornerBuffer = new Vector3[4];

        private static void AddBounds(RectTransform rect, ref Bounds bounds, ref bool has)
        {
            if (rect == null || !rect.gameObject.activeInHierarchy) return;

            rect.GetWorldCorners(WorldCornerBuffer);
            for (int i = 0; i < 4; i++)
            {
                if (!has)
                {
                    bounds = new Bounds(WorldCornerBuffer[i], Vector3.zero);
                    has = true;
                }
                else
                {
                    bounds.Encapsulate(WorldCornerBuffer[i]);
                }
            }
        }

        public override void OnInitialize(object data)
        {
            base.OnInitialize(data);
            ResolveDatabase();

            if (data is Data initData)
            {
                _currentTab = initData.InitialTab;
                _selectedSlotIndex = initData.TargetSlot;
            }
            else
            {
                _currentTab = Tab.Skill;
                _selectedSlotIndex = 0;
            }
            _stagedSkill = null;
        }

        public override void OnShow()
        {
            base.OnShow();
            ActiveInstance = this;
            MenuScreen.FitContentFrameToRoot(transform as RectTransform, contentFrame);
            ResolveDatabase();
            BindEvents();

            LobbyCharacterStage.SetStageActive(true);
            if (characterPreview != null)
            {
                characterPreview.texture = LobbyCharacterStage.GetOrCreatePreviewTexture();
                characterPreview.color = Color.white;
            }

            if (skillDetailRoot != null) skillDetailRoot.SetActive(false);

            var sub = WorldMessenger.Subscriber.Scope<LoadoutScope>();
            TrackSubscription(sub.Subscribe<SkillChangedMessage>(msg => RefreshEquippedSkillSlot(msg.Slot)));
            TrackSubscription(sub.Subscribe<LoadoutChangedMessage>((LoadoutChangedMessage _) => RefreshAllEquippedSlots()));
            TrackSubscription(sub.Subscribe<BowChangedMessage>(msg => HandleBowChanged(msg.Bow)));
            TrackSubscription(sub.Subscribe<ActiveSkillSetChangedMessage>(msg => HandleActiveSetChanged(msg.ActiveSet)));
            TrackSubscription(sub.Subscribe<CardInventoryChangedMessage>((CardInventoryChangedMessage _) =>
            {
                RefreshAllEquippedSlots();
                RefreshGrid();
            }));

            SyncSetBars();
            ShowTab(_currentTab);
        }

        private void OnRectTransformDimensionsChange()
        {
            MenuScreen.FitContentFrameToRoot(transform as RectTransform, contentFrame);
        }

        private void Update()
        {
            if (patternContainer != null && !Mathf.Approximately(patternRotationSpeed, 0f))
            {
                patternContainer.Rotate(0f, 0f, patternRotationSpeed * Time.unscaledDeltaTime, Space.Self);
            }

            if (!IsShowing) return;
            if (UIManager.HasInstance && (UIManager.Instance.IsAnyModalOpen || UIManager.Instance.WasClosedThisFrame))
            {
                return;
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (skillDetailRoot != null && skillDetailRoot.activeSelf)
                {
                    skillDetailRoot.SetActive(false);
                }
                else
                {
                    CloseScreenBackToMenu();
                }
            }
        }

        private void ResolveDatabase()
        {
            if (database != null) return;
            database = PlayerLoadoutManager.HasInstance && PlayerLoadoutManager.Instance.Database != null
                ? PlayerLoadoutManager.Instance.Database
                : AssetLoader.Load<LoadoutDatabase>("LoadoutDatabase");
        }

        private void CollectInitialGridSlots()
        {
            _gridSlots.Clear();
            if (gridContent == null) return;

            for (int i = 0; i < gridContent.childCount; i++)
            {
                CanvasSkillCardSlot slot = gridContent.GetChild(i).GetComponent<CanvasSkillCardSlot>();
                if (slot != null)
                {
                    slot.InitializeSlot(_gridSlots.Count, database != null ? database.FontAsset : null);
                    slot.Clicked -= OnGridSlotClicked;
                    slot.Clicked += OnGridSlotClicked;
                    _gridSlots.Add(slot);
                }
            }

            if (gridSlotTemplate == null && _gridSlots.Count > 0)
            {
                gridSlotTemplate = _gridSlots[0];
            }
        }

        private void EnsureGridSlotPool(int count)
        {
            if (gridContent == null || gridSlotTemplate == null) return;
            TMP_FontAsset font = database != null ? database.FontAsset : null;

            while (_gridSlots.Count < count)
            {
                CanvasSkillCardSlot clone = Instantiate(gridSlotTemplate, gridContent);
                clone.name = $"grid_slot{_gridSlots.Count + 1}";
                clone.InitializeSlot(_gridSlots.Count, font);
                clone.Clicked -= OnGridSlotClicked;
                clone.Clicked += OnGridSlotClicked;
                _gridSlots.Add(clone);
            }
        }

        private void BindEvents()
        {
            if (_eventsBound) return;
            _eventsBound = true;

            if (backButton != null) backButton.onClick.AddListener(CloseScreenBackToMenu);
            if (helpButton != null)
            {
                MenuScreen.ApplyHelpButtonStyle(helpButton);
                helpButton.onClick.AddListener(() =>
                {
                    ButtonAudioManager.PlayClick();
                    HelpHudButton.ToggleGuide(_currentTab == Tab.Bow ? HelpGuideTab.Bow : HelpGuideTab.Skill);
                });
            }

            if (switchTabOptionBar != null)
            {
                switchTabOptionBar.OptionSelected += idx => ShowTab(idx == 1 ? Tab.Bow : Tab.Skill);
            }
            if (skillSetOptionBar != null)
            {
                skillSetOptionBar.OptionSelected += idx => PlayerLoadoutManager.Instance?.SetActiveSkillSet(idx);
            }
            if (bowSetOptionBar != null)
            {
                bowSetOptionBar.OptionSelected += idx => PlayerLoadoutManager.Instance?.SetActiveSkillSet(idx);
            }

            if (ascDecButton != null)
            {
                ascDecButton.onClick.AddListener(() =>
                {
                    ButtonAudioManager.PlayClick();
                    _isAscending = !_isAscending;
                    UpdateAscDecLabel();
                    RefreshGrid();
                });
            }

            if (equippedSkillSlots != null)
            {
                TMP_FontAsset font = database != null ? database.FontAsset : null;
                for (int i = 0; i < equippedSkillSlots.Length; i++)
                {
                    int captured = i;
                    CanvasSkillCardSlot slot = equippedSkillSlots[i];
                    if (slot == null) continue;
                    slot.InitializeSlot(captured, font);
                    slot.Clicked += _ => OnEquippedSkillSlotClicked(captured);
                }
            }

            if (selectPlaceSlot != null)
            {
                selectPlaceSlot.InitializeSlot(-1, database != null ? database.FontAsset : null);
                selectPlaceSlot.Clicked += _ => ClearStaging();
            }

            if (detailCloseButton != null)
            {
                detailCloseButton.onClick.AddListener(() =>
                {
                    ButtonAudioManager.PlayClick();
                    if (skillDetailRoot != null) skillDetailRoot.SetActive(false);
                });
            }
        }

        private void CloseScreenBackToMenu()
        {
            ButtonAudioManager.PlayClick();
            ClearStaging();
            if (skillDetailRoot != null) skillDetailRoot.SetActive(false);
            CloseSelf(playAnimation: false);
        }

        private void ShowTab(Tab tab)
        {
            _currentTab = tab;
            bool isSkill = tab == Tab.Skill;

            if (loadedSkillPanelRoot != null) loadedSkillPanelRoot.SetActive(isSkill);
            if (selectPlaceSlot != null) selectPlaceSlot.gameObject.SetActive(isSkill);
            if (!isSkill && skillDetailRoot != null) skillDetailRoot.SetActive(false);
            if (bowStandRoot != null) bowStandRoot.SetActive(!isSkill);

            if (switchTabOptionBar != null)
            {
                switchTabOptionBar.Select(isSkill ? 0 : 1, notify: false);
            }

            if (isSkill)
            {
                ClearStaging();
                RefreshAllEquippedSlots();
                SelectEquippedSlot(_selectedSlotIndex);
            }
            else
            {
                ClearStaging();
                RefreshBowStand();
            }

            UpdateAscDecLabel();
            RefreshGrid();
            if (gridScrollRect != null) gridScrollRect.verticalNormalizedPosition = 1f;

            HelpHudButton.NotifyContextChanged(isSkill ? HelpGuideTab.Skill : HelpGuideTab.Bow);
        }

        private void SyncSetBars()
        {
            int activeSet = PlayerLoadoutManager.Instance != null ? PlayerLoadoutManager.Instance.ActiveSkillSet : 0;
            if (skillSetOptionBar != null) skillSetOptionBar.Select(activeSet, notify: false);
            if (bowSetOptionBar != null) bowSetOptionBar.Select(activeSet, notify: false);
        }

        private void HandleActiveSetChanged(int activeSet)
        {
            SyncSetBars();
            RefreshAllEquippedSlots();
            RefreshBowStand();
            if (_currentTab == Tab.Bow) RefreshGrid();
        }

        private void HandleBowChanged(BowData bow)
        {
            RefreshBowStand(bow);
            if (_currentTab == Tab.Bow)
            {
                for (int i = 0; i < _gridSlots.Count; i++)
                {
                    CanvasSkillCardSlot slot = _gridSlots[i];
                    if (slot == null) continue;
                    bool match = slot.Bow != null && bow != null && slot.Bow.BowId == bow.BowId;
                    slot.SetSelected(match);
                }
            }
        }

        private void RefreshAllEquippedSlots()
        {
            if (equippedSkillSlots == null) return;
            for (int i = 0; i < equippedSkillSlots.Length; i++)
            {
                RefreshEquippedSkillSlot(i);
            }
        }

        private void RefreshEquippedSkillSlot(int slotIndex)
        {
            if (equippedSkillSlots == null || slotIndex < 0 || slotIndex >= equippedSkillSlots.Length) return;
            CanvasSkillCardSlot slot = equippedSkillSlots[slotIndex];
            if (slot == null) return;

            SkillData skill = PlayerLoadoutManager.Instance != null ? PlayerLoadoutManager.Instance.GetEquippedSkill(slotIndex) : null;
            if (skill != null)
            {
                string id = !string.IsNullOrEmpty(skill.SkillId) ? skill.SkillId : skill.name;
                var inv = PlayerSkillInventory.Instance;
                int level = inv != null ? inv.GetLevel(id) : 1;
                int cards = inv != null ? inv.GetCards(id) : 0;
                int req = inv != null ? inv.GetRequiredCards(id) : 5;
                slot.SetupSkill(skill, level, cards, req, database != null ? database.Frames : null, database != null ? database.FontAsset : null);
            }
            else
            {
                slot.Clear();
            }
            slot.SetSelected(slotIndex == _selectedSlotIndex);
        }

        private void SelectEquippedSlot(int slotIndex)
        {
            _selectedSlotIndex = Mathf.Clamp(slotIndex, 0, equippedSkillSlots != null ? Mathf.Max(0, equippedSkillSlots.Length - 1) : 4);
            if (equippedSkillSlots == null) return;

            for (int i = 0; i < equippedSkillSlots.Length; i++)
            {
                if (equippedSkillSlots[i] != null) equippedSkillSlots[i].SetSelected(i == _selectedSlotIndex);
            }
        }

        private void OnEquippedSkillSlotClicked(int slotIndex)
        {
            float now = Time.unscaledTime;
            bool isDoubleClick = (slotIndex == _lastLoadedClickIndex && (now - _lastLoadedClickTime) <= DoubleClickThreshold);
            _lastLoadedClickTime = now;
            _lastLoadedClickIndex = slotIndex;

            if (_stagedSkill != null)
            {
                ButtonAudioManager.PlayClick();
                PlayerLoadoutManager.Instance?.EquipSkillToSlot(slotIndex, _stagedSkill);
                ClearStaging();
                SelectEquippedSlot(slotIndex);
                return;
            }

            ButtonAudioManager.PlayClick();
            SelectEquippedSlot(slotIndex);

            if (isDoubleClick && PlayerLoadoutManager.HasInstance)
            {
                SkillData equipped = PlayerLoadoutManager.Instance.GetEquippedSkill(slotIndex);
                if (equipped != null) ShowSkillDetail(equipped);
            }
        }

        private void RefreshGrid()
        {
            ResolveDatabase();
            if (database == null) return;

            var inv = PlayerSkillInventory.Instance;
            TMP_FontAsset font = database.FontAsset;

            if (_currentTab == Tab.Bow)
            {
                List<BowData> bows = _isAscending
                    ? database.Bows.Where(b => b != null).OrderBy(b => (int)b.Rarity).ThenBy(b => b.DisplayName).ToList()
                    : database.Bows.Where(b => b != null).OrderByDescending(b => (int)b.Rarity).ThenBy(b => b.DisplayName).ToList();

                EnsureGridSlotPool(bows.Count);
                BowData equippedBow = PlayerLoadoutManager.Instance != null ? PlayerLoadoutManager.Instance.EquippedBow : null;

                for (int i = 0; i < _gridSlots.Count; i++)
                {
                    CanvasSkillCardSlot slot = _gridSlots[i];
                    if (slot == null) continue;
                    if (i < bows.Count)
                    {
                        BowData bow = bows[i];
                        slot.gameObject.SetActive(true);
                        string id = !string.IsNullOrEmpty(bow.BowId) ? bow.BowId : bow.name;
                        int level = inv != null ? inv.GetLevel(id) : 1;
                        int cards = inv != null ? inv.GetCards(id) : 0;
                        int req = inv != null ? inv.GetRequiredCards(id) : 2;
                        slot.SetupBow(bow, level, cards, req, database.BowFrames, database.Frames, font);
                        slot.SetSelected(equippedBow != null && bow.BowId == equippedBow.BowId);
                    }
                    else
                    {
                        slot.gameObject.SetActive(false);
                    }
                }
            }
            else
            {
                List<SkillData> skills = _isAscending
                    ? database.Skills.Where(s => s != null).OrderBy(s => (int)s.Rarity).ThenBy(s => s.DisplayName).ToList()
                    : database.Skills.Where(s => s != null).OrderByDescending(s => (int)s.Rarity).ThenBy(s => s.DisplayName).ToList();

                EnsureGridSlotPool(skills.Count);

                for (int i = 0; i < _gridSlots.Count; i++)
                {
                    CanvasSkillCardSlot slot = _gridSlots[i];
                    if (slot == null) continue;
                    if (i < skills.Count)
                    {
                        SkillData skill = skills[i];
                        slot.gameObject.SetActive(true);
                        string id = !string.IsNullOrEmpty(skill.SkillId) ? skill.SkillId : skill.name;
                        int level = inv != null ? inv.GetLevel(id) : 1;
                        int cards = inv != null ? inv.GetCards(id) : 0;
                        int req = inv != null ? inv.GetRequiredCards(id) : 5;
                        slot.SetupSkill(skill, level, cards, req, database.Frames, font);
                        slot.SetSelected(_stagedSkill != null && skill == _stagedSkill);
                    }
                    else
                    {
                        slot.gameObject.SetActive(false);
                    }
                }
            }
        }

        private void OnGridSlotClicked(CanvasSkillCardSlot clicked)
        {
            if (clicked == null) return;
            ButtonAudioManager.PlayClick();

            float now = Time.unscaledTime;
            bool isDoubleClick = (clicked == _lastClickedGridSlot && (now - _lastGridClickTime) <= DoubleClickThreshold);
            _lastGridClickTime = now;
            _lastClickedGridSlot = clicked;

            if (_currentTab == Tab.Bow)
            {
                if (clicked.Bow != null)
                {
                    PlayerLoadoutManager.Instance?.EquipBow(clicked.Bow);
                }
                return;
            }

            if (clicked.Skill != null)
            {
                StageSkill(clicked.Skill, showDetail: isDoubleClick);
            }
        }

        private void StageSkill(SkillData skill, bool showDetail)
        {
            _stagedSkill = skill;
            if (selectPlaceSlot != null)
            {
                string id = !string.IsNullOrEmpty(skill.SkillId) ? skill.SkillId : skill.name;
                var inv = PlayerSkillInventory.Instance;
                int level = inv != null ? inv.GetLevel(id) : 1;
                int cards = inv != null ? inv.GetCards(id) : 0;
                int req = inv != null ? inv.GetRequiredCards(id) : 5;
                selectPlaceSlot.SetupSkill(skill, level, cards, req, database != null ? database.Frames : null, database != null ? database.FontAsset : null);
            }

            for (int i = 0; i < _gridSlots.Count; i++)
            {
                if (_gridSlots[i] != null) _gridSlots[i].SetSelected(_gridSlots[i].Skill == skill);
            }

            if (showDetail)
            {
                ShowSkillDetail(skill);
            }
            else if (skillDetailRoot != null && skillDetailRoot.activeSelf)
            {
                PopulateSkillDetail(skill);
            }
        }

        private void ClearStaging()
        {
            _stagedSkill = null;
            if (selectPlaceSlot != null)
            {
                selectPlaceSlot.Clear();
                if (_currentTab == Tab.Bow) selectPlaceSlot.gameObject.SetActive(false);
            }

            if (_currentTab == Tab.Skill)
            {
                for (int i = 0; i < _gridSlots.Count; i++)
                {
                    if (_gridSlots[i] != null) _gridSlots[i].SetSelected(false);
                }
            }
        }

        private void RefreshBowStand(BowData bow = null)
        {
            if (bow == null)
            {
                bow = PlayerLoadoutManager.Instance != null ? PlayerLoadoutManager.Instance.EquippedBow : null;
                if (bow == null && database != null && database.Bows != null && database.Bows.Count > 0)
                {
                    bow = database.Bows[0];
                }
            }
            if (bow == null) return;

            if (equippedBowSlot != null)
            {
                string id = !string.IsNullOrEmpty(bow.BowId) ? bow.BowId : bow.name;
                var inv = PlayerSkillInventory.Instance;
                int level = inv != null ? inv.GetLevel(id) : 1;
                int cards = inv != null ? inv.GetCards(id) : 0;
                int req = inv != null ? inv.GetRequiredCards(id) : 2;
                equippedBowSlot.SetupBow(bow, level, cards, req, database != null ? database.BowFrames : null, database != null ? database.Frames : null, database != null ? database.FontAsset : null);
            }

            var visual = GetRarityVisual(bow.Rarity);
            if (bowNameText != null) bowNameText.text = bow.DisplayName;
            if (bowRarityText != null)
            {
                bowRarityText.text = visual.label;
                bowRarityText.color = visual.color;
            }

            if (damageValueText != null) damageValueText.text = bow.Damage.ToString();
            if (drawSpeedValueText != null) drawSpeedValueText.text = bow.AttackSpeedMultiplier.ToString("0.#") + "x";
            if (arrowSpeedValueText != null) arrowSpeedValueText.text = bow.ArrowSpeed.ToString("0.#");

            if (abilityNameText != null)
            {
                if (bow.Passive != null && !string.IsNullOrEmpty(bow.Passive.PassiveName))
                    abilityNameText.text = bow.Passive.PassiveName;
                else if (bow.Passive != null)
                    abilityNameText.text = bow.Passive.GetType().Name.Replace("Passive", "");
                else
                    abilityNameText.text = "None";
            }
        }

        private void ShowSkillDetail(SkillData skill)
        {
            if (skill == null || skillDetailRoot == null) return;
            skillDetailRoot.SetActive(true);
            PopulateSkillDetail(skill);
        }

        private void PopulateSkillDetail(SkillData skill)
        {
            if (skill == null) return;

            if (detailSkillSlot != null)
            {
                string id = !string.IsNullOrEmpty(skill.SkillId) ? skill.SkillId : skill.name;
                var inv = PlayerSkillInventory.Instance;
                int level = inv != null ? inv.GetLevel(id) : 1;
                int cards = inv != null ? inv.GetCards(id) : 0;
                int req = inv != null ? inv.GetRequiredCards(id) : 5;
                detailSkillSlot.SetupSkill(skill, level, cards, req, database != null ? database.Frames : null, database != null ? database.FontAsset : null);
            }

            if (detailRarityText != null)
            {
                detailRarityText.text = skill.Rarity.ToString();
                detailRarityText.color = GetRarityColor(skill.Rarity);
            }
            if (detailNameText != null) detailNameText.text = !string.IsNullOrEmpty(skill.DisplayName) ? skill.DisplayName : skill.name;
            if (detailCooldownValueText != null) detailCooldownValueText.text = $"{skill.Cooldown:0.#}s";
            if (detailCategoryText != null) detailCategoryText.text = "Ability";
            if (detailTypeText != null) detailTypeText.text = ResolveSkillTypeLabel(skill);
            if (detailDescriptionText != null) detailDescriptionText.text = !string.IsNullOrEmpty(skill.Description) ? skill.Description : "No skill description available.";
        }

        private static string ResolveSkillTypeLabel(SkillData skill)
        {
            string typeName = skill.GetType().Name;
            if (typeName.Contains("Summon") || typeName.Contains("Meteor") || typeName.Contains("ArrowRain")) return "Summon";
            if (typeName.Contains("Immortal") || typeName.Contains("Shield") || typeName.Contains("Heal")) return "Buff";
            if (typeName.Contains("Clone") || typeName.Contains("Teleport")) return "Utility";
            return "Magic";
        }

        public static (string label, Color color) GetRarityVisual(BowRarity rarity)
        {
            return rarity switch
            {
                BowRarity.Common => ("Common", new Color(0.95f, 0.95f, 0.95f, 1f)),
                BowRarity.Rare => ("Rare", new Color(0.18f, 0.65f, 1f, 1f)),
                BowRarity.Heroic => ("Heroic", new Color(1f, 0.25f, 0.25f, 1f)),
                BowRarity.Legendary => ("Legendary", new Color(1f, 0.82f, 0.1f, 1f)),
                _ => (rarity.ToString(), Color.white)
            };
        }

        public static Color GetRarityColor(SkillRarity rarity)
        {
            return rarity switch
            {
                SkillRarity.Common => new Color(0.85f, 0.85f, 0.85f, 1f),
                SkillRarity.Rare => new Color(0.29f, 0.64f, 1f, 1f),
                SkillRarity.Heroic => new Color(0.72f, 0.42f, 1f, 1f),
                SkillRarity.Legendary => new Color(1f, 0.72f, 0.12f, 1f),
                _ => Color.white
            };
        }

        private void UpdateAscDecLabel()
        {
            if (ascDecLabel != null)
            {
                ascDecLabel.text = _isAscending ? "Ascending" : "Descending";
            }
        }
    }
}
