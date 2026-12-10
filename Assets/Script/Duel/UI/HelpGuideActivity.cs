using AOG.Core.Assets;
using AOG.Core.PubSub;
using AOG.Core.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ZBase.Foundation.PubSub;

namespace AOG.Duel
{
    /// <summary>
    /// Thành phần thật trên màn Loadout mà một bước hướng dẫn chỉ vào. Con trỏ tự bám theo vị trí thật của thành phần
    /// thay vì dùng toạ độ cố định (nên không bị lệch khi bố cục / tỉ lệ màn hình thay đổi).
    /// </summary>
    public enum HelpPointerTarget
    {
        None,
        TabBar,
        GridArea,
        GridFirstSlot,
        SelectPlaceSlot,
        EquippedSkillSlots,
        SkillSetBar,
        BowPreview,
        BowSlot,
        BackButton
    }

    /// <summary>
    /// Lớp phủ hướng dẫn tương tác trực quan (chỉ ngón tay trực tiếp vào từng nút trên màn Menu, Skill, Bow).
    /// Kế thừa BaseActivity (ZBase.UnityScreenNavigator), không làm tối màn hình và không khóa góc nhìn.
    /// </summary>
    public sealed class HelpGuideActivity : BaseActivity
    {
        public const string ResourceKey = "UI/HelpGuideActivity";
        public const string FingerSpriteResourceKey = "UI/TutorialFingerPointer";

        private enum FingerDir
        {
            Up,
            Down,
            Left,
            Right
        }

        private readonly struct GuideStep
        {
            public readonly string Title;
            public readonly string Description;
            public readonly string PointerLabel;
            public readonly Vector2 PointerPos;
            public readonly Vector2 CardPos;
            public readonly FingerDir PointDirection;
            public readonly HelpPointerTarget Target;

            public GuideStep(string title, string description, string pointerLabel, Vector2 pointerPos, Vector2 cardPos,
                FingerDir pointDirection, HelpPointerTarget target = HelpPointerTarget.None)
            {
                Title = title;
                Description = description;
                PointerLabel = pointerLabel;
                PointerPos = pointerPos;
                CardPos = cardPos;
                PointDirection = pointDirection;
                Target = target;
            }
        }

        [Header("Khung Gợi Ý Gọn")]
        [SerializeField] private RectTransform cardPanel;
        [SerializeField] private TMP_Text stepBadgeText;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text bodyText;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button prevButton;
        [SerializeField] private Button nextButton;
        [SerializeField] private TMP_Text nextButtonLabel;

        [Header("Ngón Tay Chỉ Dẫn Trực Tiếp")]
        [SerializeField] private RectTransform pointerBadge;
        [SerializeField] private RectTransform fingerIconRect;
        [SerializeField] private Image fingerIconImage;
        [SerializeField] private RectTransform labelPillRect;
        [SerializeField] private TMP_Text pointerText;

        private HelpGuideTab _currentTab = HelpGuideTab.Menu;
        private int _stepIndex;
        private GuideStep[] _activeSteps;
        private Vector2 _pointerBasePos;
        private Vector2 _targetCardPos;
        private Vector2 _bobDirection = Vector2.down;
        private GuideStep _currentStep;
        private bool _hasStep;
        private FingerDir _appliedDir = FingerDir.Down;
        private float _nextTargetRefreshTime;

        // Nửa chiều dài ngón tay (ảnh 82px): đầu ngón nằm cách tâm khoảng này.
        private const float FingerTipOffset = 34f;
        private const float TargetRefreshInterval = 0.25f;

        private static readonly GuideStep[] MenuSteps =
        {
            new(
                "TRANG BỊ & NGOẠI HÌNH",
                "• SKIN: Đổi nhân vật.\n• SKILL & BOW: Chọn 5 chiêu thức và Cung.",
                "SKIN / SKILL / BOW",
                new Vector2(-460f, 30f),
                new Vector2(60f, 40f),
                FingerDir.Left),

            new(
                "BỘ CHIÊU TRÊN BỆ ĐỨNG",
                "• Bấm vào 5 ô Skill để sửa nhanh.\n• Bấm I – IV để đổi giữa 4 bộ chiêu.",
                "5 Ô SKILL & SET I–IV",
                new Vector2(0f, -155f),
                new Vector2(0f, 130f),
                FingerDir.Down),

            new(
                "CHỌN CHẾ ĐỘ CHƠI",
                "• TIP: Tập 4 bước.\n• PVE: Đấu Bot.\n• PVP: LOCAL 1 máy hoặc ONLINE 2 máy.",
                "HƯỚNG DẪN / PVE / PVP",
                new Vector2(430f, -258f),
                new Vector2(-90f, -60f),
                FingerDir.Right),

            new(
                "CÀI ĐẶT & ĐỔI PHÍM",
                "Chỉnh Âm lượng, Toàn màn hình, Đổi phím P1/P2 và chọn bộ chiêu P2.",
                "CÀI ĐẶT",
                new Vector2(843f, 295f),
                new Vector2(180f, 120f),
                FingerDir.Up)
        };

        private static readonly GuideStep[] SkillSteps =
        {
            new(
                "ĐỔI TAB & SẮP XẾP",
                "• Chuyển nhanh giữa tab SKILL và BOW.\n• Bấm ASC/DESC để xếp theo độ hiếm.",
                "TAB SKILL / BOW",
                new Vector2(513f, 335f),
                new Vector2(-120f, 150f),
                FingerDir.Up,
                HelpPointerTarget.TabBar),

            new(
                "CUỘN & CHỌN CHIÊU",
                "• Kéo trong nền bảng để cuộn.\n• Chạm vào 1 thẻ để chọn chiêu.",
                "CHẠM CHỌN CHIÊU",
                new Vector2(160f, -40f),
                new Vector2(-340f, -30f),
                FingerDir.Right,
                HelpPointerTarget.GridFirstSlot),

            new(
                "Ô CHỜ LẮP CHIÊU",
                "Chiêu vừa chọn nằm ở đây. Bấm tiếp vào 1 trong 5 ô phía trên để gắn!",
                "Ô CHỜ LẮP CHIÊU",
                new Vector2(-364f, -150f),
                new Vector2(60f, -230f),
                FingerDir.Down,
                HelpPointerTarget.SelectPlaceSlot),

            new(
                "5 Ô SKILL & 4 SET",
                "• 5 ô trên là phím 1..5 khi đấu.\n• I–IV để lưu 4 bộ chiêu khác nhau.",
                "5 Ô CHIÊU & SET I–IV",
                new Vector2(-367f, 255f),
                new Vector2(-20f, -80f),
                FingerDir.Down,
                HelpPointerTarget.EquippedSkillSlots)
        };

        private static readonly GuideStep[] BowSteps =
        {
            new(
                "CUỘN & ĐEO CUNG",
                "• Kéo nền bảng để xem danh sách.\n• Chạm 1 thẻ Cung để đeo ngay!",
                "CHẠM ĐỂ ĐEO CUNG",
                new Vector2(165f, -40f),
                new Vector2(-340f, 30f),
                FingerDir.Right,
                HelpPointerTarget.GridFirstSlot),

            new(
                "XEM TRƯỚC & CHỈ SỐ",
                "Nhân vật cầm cung mới ngay, kèm Sát thương, Tốc đánh và Nội tại.",
                "NHÂN VẬT & CHỈ SỐ",
                new Vector2(-378f, -120f),
                new Vector2(70f, -190f),
                FingerDir.Down,
                HelpPointerTarget.BowPreview),

            new(
                "QUAY VỀ MENU",
                "Chọn xong Cung và Skill, bấm Back góc trên trái để về sảnh!",
                "QUAY VỀ MENU",
                new Vector2(-745f, 295f),
                new Vector2(-240f, 160f),
                FingerDir.Up,
                HelpPointerTarget.BackButton)
        };

        protected override void Awake()
        {
            base.Awake();
            RoundIconButton.Apply(closeButton, 56f, 1.6f, RoundIconButton.CloseRed);
            if (closeButton != null) closeButton.onClick.AddListener(HandleCloseClicked);
            if (prevButton != null) prevButton.onClick.AddListener(HandlePrevClicked);
            if (nextButton != null) nextButton.onClick.AddListener(HandleNextClicked);

            if (fingerIconImage != null && fingerIconImage.sprite == null)
            {
                fingerIconImage.sprite = AssetLoader.Load<Sprite>(FingerSpriteResourceKey);
            }
        }

        public override void OnInitialize(object data)
        {
            _currentTab = data is HelpGuideTab tab ? tab : HelpGuideTab.Menu;
            _stepIndex = 0;
        }

        public override void OnShow()
        {
            base.OnShow();
            TrackSubscription(
                WorldMessenger.Subscriber.Scope<TutorialScope>()
                    .Subscribe<HelpGuideContextChangedMessage>(HandleContextChanged));
            ApplyCurrentStep(instantCardMove: true);
        }

        private void Update()
        {
            if (!IsShowing) return;

            // Bố cục có thể đổi sau khi mở (cuộn danh sách, đổi tab, co giãn màn hình) nên cập nhật vị trí con trỏ vài lần mỗi giây.
            if (_hasStep && _currentStep.Target != HelpPointerTarget.None && Time.unscaledTime >= _nextTargetRefreshTime)
            {
                _nextTargetRefreshTime = Time.unscaledTime + TargetRefreshInterval;
                RefreshPointerFromTarget();
            }

            if (pointerBadge != null)
            {
                float bob = Mathf.Sin(Time.unscaledTime * 6f) * 10f;
                pointerBadge.anchoredPosition = _pointerBasePos + _bobDirection * bob;
            }

            if (cardPanel != null)
            {
                cardPanel.anchoredPosition = Vector2.Lerp(
                    cardPanel.anchoredPosition,
                    _targetCardPos,
                    1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
            }
        }

        private void HandleContextChanged(HelpGuideContextChangedMessage msg)
        {
            if (_currentTab == msg.Tab) return;
            _currentTab = msg.Tab;
            _stepIndex = 0;
            ApplyCurrentStep(instantCardMove: false);
        }

        private void ApplyCurrentStep(bool instantCardMove)
        {
            _activeSteps = _currentTab switch
            {
                HelpGuideTab.Skill => SkillSteps,
                HelpGuideTab.Bow => BowSteps,
                _ => MenuSteps
            };

            _stepIndex = Mathf.Clamp(_stepIndex, 0, _activeSteps.Length - 1);
            GuideStep step = _activeSteps[_stepIndex];

            string tabPrefix = _currentTab switch
            {
                HelpGuideTab.Skill => "SKILL",
                HelpGuideTab.Bow => "BOW",
                _ => "MENU"
            };

            if (stepBadgeText != null) stepBadgeText.text = $"{tabPrefix} • {_stepIndex + 1}/{_activeSteps.Length}";
            if (titleText != null) titleText.text = step.Title;
            if (bodyText != null) bodyText.text = step.Description;

            if (pointerText != null) pointerText.text = step.PointerLabel;
            _pointerBasePos = step.PointerPos;
            ApplyFingerOrientation(step.PointDirection);

            if (pointerBadge != null)
            {
                pointerBadge.anchoredPosition = _pointerBasePos;
            }

            _currentStep = step;
            _hasStep = true;
            RefreshPointerFromTarget();

            if (labelPillRect != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(labelPillRect);
            }

            _targetCardPos = step.CardPos;
            if (instantCardMove && cardPanel != null)
            {
                cardPanel.anchoredPosition = _targetCardPos;
            }

            if (prevButton != null)
            {
                prevButton.gameObject.SetActive(_stepIndex > 0);
            }

            if (nextButtonLabel != null)
            {
                nextButtonLabel.text = _stepIndex >= _activeSteps.Length - 1 ? "XONG ✓" : "TIẾP ▶";
            }
        }

        /// <summary>
        /// Đặt con trỏ đúng lên thành phần thật mà bước hiện tại chỉ vào. Nếu không tìm thấy thành phần (hoặc bước này
        /// không có mục tiêu) thì giữ nguyên toạ độ cố định đã khai báo. Nếu không đủ chỗ trên màn hình thì tự lật hướng ngón tay.
        /// </summary>
        private void RefreshPointerFromTarget()
        {
            if (!_hasStep || _currentStep.Target == HelpPointerTarget.None || pointerBadge == null) return;

            LoadoutScreen screen = LoadoutScreen.ActiveInstance;
            RectTransform parent = pointerBadge.parent as RectTransform;
            if (screen == null || parent == null) return;
            if (!screen.TryGetHelpTargetBounds(_currentStep.Target, out Bounds worldBounds)) return;

            // Khung bao của mục tiêu, đổi sang hệ toạ độ của lớp chứa con trỏ.
            Vector3 a = parent.InverseTransformPoint(worldBounds.min);
            Vector3 b = parent.InverseTransformPoint(worldBounds.max);
            Rect target = Rect.MinMaxRect(
                Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y),
                Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));

            FingerDir dir = _currentStep.PointDirection;
            Vector2 center = ComputeBadgeCenter(target, dir);
            Rect area = parent.rect;
            if (!IsInsideWithMargin(area, center, 70f))
            {
                dir = FlipDirection(dir);
                center = ComputeBadgeCenter(target, dir);
            }

            if (dir != _appliedDir) ApplyFingerOrientation(dir);

            Vector2 anchorReference = new Vector2(
                area.x + area.width * pointerBadge.anchorMin.x,
                area.y + area.height * pointerBadge.anchorMin.y);
            _pointerBasePos = center - anchorReference;
        }

        private static Vector2 ComputeBadgeCenter(Rect target, FingerDir dir)
        {
            // Đầu ngón tay chạm vào trong mép mục tiêu một đoạn (mục tiêu càng lớn càng sâu), thân ngón nằm phía ngoài.
            float inset = Mathf.Clamp(Mathf.Min(target.width, target.height) * 0.3f, 8f, 120f);
            switch (dir)
            {
                case FingerDir.Up:
                    return new Vector2(target.center.x, target.yMin + inset - FingerTipOffset);
                case FingerDir.Down:
                    return new Vector2(target.center.x, target.yMax - inset + FingerTipOffset);
                case FingerDir.Left:
                    return new Vector2(target.xMax - inset + FingerTipOffset, target.center.y);
                default:
                    return new Vector2(target.xMin + inset - FingerTipOffset, target.center.y);
            }
        }

        private static bool IsInsideWithMargin(Rect area, Vector2 point, float margin)
        {
            return point.x >= area.xMin + margin && point.x <= area.xMax - margin &&
                   point.y >= area.yMin + margin && point.y <= area.yMax - margin;
        }

        private static FingerDir FlipDirection(FingerDir dir)
        {
            switch (dir)
            {
                case FingerDir.Up: return FingerDir.Down;
                case FingerDir.Down: return FingerDir.Up;
                case FingerDir.Left: return FingerDir.Right;
                default: return FingerDir.Left;
            }
        }

        private void ApplyFingerOrientation(FingerDir dir)
        {
            _appliedDir = dir;
            float rotZ;
            Vector2 labelOffset;
            switch (dir)
            {
                case FingerDir.Up:
                    rotZ = 0f;
                    _bobDirection = Vector2.up;
                    labelOffset = new Vector2(0f, -54f);
                    break;
                case FingerDir.Down:
                    rotZ = 180f;
                    _bobDirection = Vector2.down;
                    labelOffset = new Vector2(0f, 54f);
                    break;
                case FingerDir.Left:
                    rotZ = 90f;
                    _bobDirection = Vector2.left;
                    labelOffset = new Vector2(0f, -54f);
                    break;
                default:
                    rotZ = -90f;
                    _bobDirection = Vector2.right;
                    labelOffset = new Vector2(0f, -54f);
                    break;
            }

            if (fingerIconRect != null)
            {
                fingerIconRect.localRotation = Quaternion.Euler(0f, 0f, rotZ);
            }
            if (labelPillRect != null)
            {
                labelPillRect.anchoredPosition = labelOffset;
            }
        }

        private void HandlePrevClicked()
        {
            ButtonAudioManager.PlayClick();
            if (_stepIndex > 0)
            {
                _stepIndex--;
                ApplyCurrentStep(instantCardMove: false);
            }
        }

        private void HandleNextClicked()
        {
            ButtonAudioManager.PlayClick();
            if (_activeSteps != null && _stepIndex < _activeSteps.Length - 1)
            {
                _stepIndex++;
                ApplyCurrentStep(instantCardMove: false);
                return;
            }

            CloseGuide();
        }

        private static void HandleCloseClicked()
        {
            ButtonAudioManager.PlayClick();
            CloseGuide();
        }

        private static void CloseGuide()
        {
            if (UIManager.HasInstance)
            {
                WorldMessenger.Publisher.Scope<UIScope>()
                    .Publish(new HideActivityMessage(ResourceKey, playAnimation: true), logger: WorldMessenger.QuietLogger);
            }
        }
    }
}
