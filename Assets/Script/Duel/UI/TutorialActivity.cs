using System.Collections.Generic;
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
    /// Giao diện lớp phủ Tutorial kế thừa BaseActivity (ZBase.UnityScreenNavigator).
    /// Khi bước yêu cầu thao tác bị đóng băng, làm tối toàn bộ xung quanh, chỉ khoét sáng nút cần bấm
    /// và hiển thị icon ngón tay chỉ trực tiếp vào nút đó.
    /// </summary>
    public sealed class TutorialActivity : BaseActivity
    {
        public const string ResourceKey = "UI/TutorialActivity";
        public const string FingerSpriteResourceKey = "UI/TutorialFingerPointer";

        private static readonly Vector2 CardDefaultAnchoredPos = new(0f, -135f);
        private static readonly Vector2 CardHudStepAnchoredPos = new(0f, -255f);

        [Header("Khung Nội Dung")]
        [SerializeField] private RectTransform cardPanel;
        [SerializeField] private TMP_Text stepBadgeText;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text descriptionText;
        [SerializeField] private TMP_Text actionHintText;

        [Header("Nút Điều Hướng")]
        [SerializeField] private Button nextButton;
        [SerializeField] private Image nextButtonImage;
        [SerializeField] private TMP_Text nextButtonLabel;
        [SerializeField] private Button skipButton;

        [Header("Màn Tối Spotlight & Viền Sáng Nút")]
        [SerializeField] private RectTransform spotlightScrimRoot;
        [SerializeField] private RectTransform dimTop;
        [SerializeField] private RectTransform dimBottom;
        [SerializeField] private RectTransform dimLeft;
        [SerializeField] private RectTransform dimRight;
        [SerializeField] private RectTransform highlightFrame;
        [SerializeField] private Image[] highlightFrameEdges;

        [Header("Ngón Tay Chỉ Dẫn HUD")]
        [SerializeField] private RectTransform movePointer;
        [SerializeField] private RectTransform skillPointer;
        [SerializeField] private RectTransform dodgePointer;
        [SerializeField] private RectTransform healthLeftPointer;
        [SerializeField] private RectTransform healthRightPointer;
        [SerializeField] private RectTransform timerPointer;

        private readonly Vector3[] _worldCorners = new Vector3[4];
        private RectTransform _selfRect;
        private Transform _hudRoot;
        private Canvas _hudCanvas;
        private RectTransform _moveHudRect;
        private RectTransform _skillHudRect;
        private RectTransform _hpLeftHudRect;
        private RectTransform _hpRightHudRect;
        private RectTransform _timerHudRect;
        private RectTransform _pauseHudRect;

        private TutorialHighlightTarget _currentTarget = TutorialHighlightTarget.None;
        private bool _spotlightActive;
        private bool _needGeometryRefresh;
        private Vector2Int _lastScreenSize;
        private Vector2 _targetCardPos = CardDefaultAnchoredPos;

        private Vector2 _moveBasePos;
        private Vector2 _skillBasePos;
        private Vector2 _dodgeBasePos;
        private Vector2 _hpLeftBasePos;
        private Vector2 _hpRightBasePos;
        private Vector2 _timerBasePos;
        private bool _cachedBasePositions;

        protected override void Awake()
        {
            base.Awake();
            _selfRect = transform as RectTransform;
            CachePointerPositions();
            EnsureFingerSprites();

            if (nextButton != null)
            {
                nextButton.onClick.AddListener(HandleNextClicked);
            }
            if (skipButton != null)
            {
                skipButton.onClick.AddListener(HandleSkipClicked);
            }
        }

        public override void OnInitialize(object data)
        {
            CachePointerPositions();
            if (data is TutorialStepUpdatedMessage initial)
            {
                ApplyStep(initial);
            }
        }

        public override void OnShow()
        {
            base.OnShow();
            _needGeometryRefresh = true;
            TrackSubscription(
                WorldMessenger.Subscriber.Scope<TutorialScope>()
                    .Subscribe<TutorialStepUpdatedMessage>(ApplyStep));
        }

        private void Update()
        {
            if (!IsShowing) return;

            Vector2Int currentSize = new(Screen.width, Screen.height);
            if (_needGeometryRefresh || IsTransitioning || currentSize != _lastScreenSize)
            {
                _lastScreenSize = currentSize;
                RefreshSpotlightGeometry();
            }

            if (cardPanel != null)
            {
                cardPanel.anchoredPosition = Vector2.Lerp(
                    cardPanel.anchoredPosition,
                    _targetCardPos,
                    1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
            }

            // Nhịp nhấn ngón tay rõ ràng theo hướng trỏ
            float bob = Mathf.Sin(Time.unscaledTime * 6f) * 10f;
            AnimatePointer(movePointer, _moveBasePos, -bob);
            AnimatePointer(skillPointer, _skillBasePos, -bob);
            AnimatePointer(dodgePointer, _dodgeBasePos, -bob);
            AnimatePointer(healthLeftPointer, _hpLeftBasePos, bob);
            AnimatePointer(healthRightPointer, _hpRightBasePos, bob);
            AnimatePointer(timerPointer, _timerBasePos, bob);

            // Viền sáng nhấp nháy làm nổi bật nút cần bấm
            if (_spotlightActive && highlightFrameEdges != null)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);
                Color glowColor = Color.Lerp(
                    new Color(1f, 0.78f, 0.18f, 0.85f),
                    new Color(1f, 0.96f, 0.62f, 1f),
                    pulse);
                for (int i = 0; i < highlightFrameEdges.Length; i++)
                {
                    if (highlightFrameEdges[i] != null) highlightFrameEdges[i].color = glowColor;
                }
            }
        }

        private void ApplyStep(TutorialStepUpdatedMessage msg)
        {
            if (stepBadgeText != null) stepBadgeText.text = $"BƯỚC {msg.StepIndex + 1}/{msg.TotalSteps}";
            if (titleText != null) titleText.text = msg.Title;
            if (descriptionText != null) descriptionText.text = msg.Description;
            if (actionHintText != null)
            {
                actionHintText.text = msg.ActionHint;
                actionHintText.color = msg.StepGoalCompleted
                    ? new Color(0.45f, 1f, 0.55f, 1f)
                    : new Color(1f, 0.88f, 0.4f, 1f);
            }

            bool showNextButton = !string.IsNullOrEmpty(msg.NextButtonLabel);
            if (nextButton != null && nextButton.gameObject.activeSelf != showNextButton)
            {
                nextButton.gameObject.SetActive(showNextButton);
            }
            if (nextButtonLabel != null && showNextButton) nextButtonLabel.text = msg.NextButtonLabel;
            if (nextButtonImage != null)
            {
                nextButtonImage.color = msg.StepGoalCompleted
                    ? new Color(0.2f, 0.72f, 0.36f, 1f)
                    : new Color(0.22f, 0.45f, 0.75f, 1f);
            }

            _currentTarget = msg.HighlightTarget;
            _spotlightActive = msg.SpotlightDimActive && _currentTarget != TutorialHighlightTarget.None;
            _targetCardPos = _currentTarget == TutorialHighlightTarget.HudHealthTimer
                ? CardHudStepAnchoredPos
                : CardDefaultAnchoredPos;

            bool showPointers = _spotlightActive;
            SetPointerActive(movePointer, showPointers && _currentTarget == TutorialHighlightTarget.Move);
            SetPointerActive(skillPointer, showPointers && _currentTarget == TutorialHighlightTarget.Skills);
            SetPointerActive(dodgePointer, showPointers && _currentTarget == TutorialHighlightTarget.Dodge);
            bool showHud = showPointers && _currentTarget == TutorialHighlightTarget.HudHealthTimer;
            SetPointerActive(healthLeftPointer, showHud);
            SetPointerActive(healthRightPointer, showHud);
            SetPointerActive(timerPointer, showHud);

            if (spotlightScrimRoot != null)
            {
                spotlightScrimRoot.gameObject.SetActive(_spotlightActive);
            }
            if (highlightFrame != null)
            {
                highlightFrame.gameObject.SetActive(_spotlightActive);
            }

            _needGeometryRefresh = true;
            RefreshSpotlightGeometry();
        }

        private void RefreshSpotlightGeometry()
        {
            if (_selfRect == null) _selfRect = transform as RectTransform;
            if (_selfRect == null || _selfRect.rect.width < 2f || _selfRect.rect.height < 2f) return;

            if (_needGeometryRefresh)
            {
                Canvas.ForceUpdateCanvases();
            }
            _needGeometryRefresh = false;
            if (!_spotlightActive) return;

            ResolveSceneHudRects();
            RectTransform spaceRect = (_selfRect.parent as RectTransform) ?? _selfRect;
            Rect full = spaceRect.rect;

            if (!TryResolveHoleBounds(full, out Vector2 holeMin, out Vector2 holeMax))
            {
                return;
            }

            holeMin.x = Mathf.Clamp(holeMin.x, full.xMin, full.xMax);
            holeMax.x = Mathf.Clamp(holeMax.x, holeMin.x, full.xMax);
            holeMin.y = Mathf.Clamp(holeMin.y, full.yMin, full.yMax);
            holeMax.y = Mathf.Clamp(holeMax.y, holeMin.y, full.yMax);

            ApplyScrimRect(dimTop, full.xMin, holeMax.y, full.xMax, full.yMax);
            ApplyScrimRect(dimBottom, full.xMin, full.yMin, full.xMax, holeMin.y);
            ApplyScrimRect(dimLeft, full.xMin, holeMin.y, holeMin.x, holeMax.y);
            ApplyScrimRect(dimRight, holeMax.x, holeMin.y, full.xMax, holeMax.y);

            if (highlightFrame != null)
            {
                ApplyScrimRect(highlightFrame, holeMin.x, holeMin.y, holeMax.x, holeMax.y);
            }

            // Đặt đầu ngón tay trỏ thẳng vào nút sáng
            switch (_currentTarget)
            {
                case TutorialHighlightTarget.Move:
                    _moveBasePos = new Vector2((holeMin.x + holeMax.x) * 0.5f, holeMax.y + 42f);
                    if (movePointer != null) movePointer.anchoredPosition = _moveBasePos;
                    break;
                case TutorialHighlightTarget.Dodge:
                    _dodgeBasePos = new Vector2((holeMin.x + holeMax.x) * 0.5f, holeMax.y + 42f);
                    if (dodgePointer != null) dodgePointer.anchoredPosition = _dodgeBasePos;
                    break;
                case TutorialHighlightTarget.Skills:
                    _skillBasePos = new Vector2((holeMin.x + holeMax.x) * 0.5f, holeMax.y + 42f);
                    if (skillPointer != null) skillPointer.anchoredPosition = _skillBasePos;
                    break;
                case TutorialHighlightTarget.HudHealthTimer:
                    if (TryGetLocalBounds(_hpLeftHudRect, 0f, out Vector2 hpLMin, out Vector2 hpLMax))
                    {
                        _hpLeftBasePos = new Vector2((hpLMin.x + hpLMax.x) * 0.5f, hpLMin.y - 38f);
                    }
                    else
                    {
                        _hpLeftBasePos = new Vector2(full.xMin + 280f, full.yMax - 165f);
                    }

                    if (TryGetLocalBounds(_hpRightHudRect, 0f, out Vector2 hpRMin, out Vector2 hpRMax))
                    {
                        _hpRightBasePos = new Vector2((hpRMin.x + hpRMax.x) * 0.5f, hpRMin.y - 38f);
                    }
                    else
                    {
                        _hpRightBasePos = new Vector2(full.xMax - 280f, full.yMax - 165f);
                    }

                    if (TryGetLocalBounds(_timerHudRect, 0f, out Vector2 tmMin, out Vector2 tmMax))
                    {
                        _timerBasePos = new Vector2((tmMin.x + tmMax.x) * 0.5f, tmMin.y - 32f);
                    }
                    else
                    {
                        _timerBasePos = new Vector2(0f, full.yMax - 190f);
                    }

                    if (healthLeftPointer != null) healthLeftPointer.anchoredPosition = _hpLeftBasePos;
                    if (healthRightPointer != null) healthRightPointer.anchoredPosition = _hpRightBasePos;
                    if (timerPointer != null) timerPointer.anchoredPosition = _timerBasePos;
                    break;
            }
        }

        private bool TryResolveHoleBounds(Rect full, out Vector2 holeMin, out Vector2 holeMax)
        {
            switch (_currentTarget)
            {
                case TutorialHighlightTarget.Move:
                case TutorialHighlightTarget.Dodge:
                    if (TryGetLocalBounds(_moveHudRect, 14f, out holeMin, out holeMax)) return true;
                    holeMin = new Vector2(-866f, -500f);
                    holeMax = new Vector2(-454f, -332f);
                    return true;

                case TutorialHighlightTarget.Skills:
                    if (TryGetLocalBounds(_skillHudRect, 14f, out holeMin, out holeMax)) return true;
                    holeMin = new Vector2(111f, -525f);
                    holeMax = new Vector2(889f, -307f);
                    return true;

                case TutorialHighlightTarget.HudHealthTimer:
                    holeMin = new Vector2(full.xMin, full.yMax - 180f);
                    holeMax = new Vector2(full.xMax, full.yMax);

                    bool anyFound = false;
                    float minY = full.yMax;
                    foreach (RectTransform hud in EnumerateTopHudRects())
                    {
                        if (TryGetLocalBounds(hud, 10f, out Vector2 bMin, out _))
                        {
                            if (!anyFound || bMin.y < minY)
                            {
                                minY = bMin.y;
                                anyFound = true;
                            }
                        }
                    }
                    if (anyFound)
                    {
                        holeMin = new Vector2(full.xMin, Mathf.Min(minY, full.yMax - 120f));
                    }
                    return true;

                default:
                    holeMin = Vector2.zero;
                    holeMax = Vector2.zero;
                    return false;
            }
        }

        private IEnumerable<RectTransform> EnumerateTopHudRects()
        {
            yield return _hpLeftHudRect;
            yield return _hpRightHudRect;
            yield return _timerHudRect;
            yield return _pauseHudRect;
        }

        private void ResolveSceneHudRects()
        {
            if (_hudRoot == null)
            {
                _hudRoot = UIManager.FindActiveHudRoot();
                _hudCanvas = _hudRoot != null ? _hudRoot.GetComponentInParent<Canvas>() : null;
            }
            if (_hudRoot == null) return;

            if (_moveHudRect == null) _moveHudRect = FindHudRect(_hudRoot, "MoveButton");
            if (_skillHudRect == null) _skillHudRect = FindHudRect(_hudRoot, "Skill Bar");
            if (_hpLeftHudRect == null) _hpLeftHudRect = FindHudRect(_hudRoot, "PlayerHealthBar");
            if (_hpRightHudRect == null) _hpRightHudRect = FindHudRect(_hudRoot, "EnemyHealthBar");
            if (_timerHudRect == null) _timerHudRect = FindHudRect(_hudRoot, "MatchTimerDigitsContainer");
            if (_pauseHudRect == null) _pauseHudRect = FindHudRect(_hudRoot, "PauseButtonHUD");
        }

        private static RectTransform FindHudRect(Transform root, string childName)
        {
            if (root == null) return null;
            Transform t = root.Find(childName);
            return t as RectTransform;
        }

        private bool TryGetLocalBounds(RectTransform target, float padding, out Vector2 localMin, out Vector2 localMax)
        {
            if (target == null || !target.gameObject.activeInHierarchy || _selfRect == null)
            {
                localMin = Vector2.zero;
                localMax = Vector2.zero;
                return false;
            }

            RectTransform spaceRect = (_selfRect.parent as RectTransform) ?? _selfRect;
            Canvas targetCanvas = _hudCanvas != null ? _hudCanvas : target.GetComponentInParent<Canvas>();
            Camera cam = targetCanvas != null && targetCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? targetCanvas.worldCamera
                : null;

            target.GetWorldCorners(_worldCorners);

            float minX = float.MaxValue;
            float minY = float.MaxValue;
            float maxX = float.MinValue;
            float maxY = float.MinValue;

            for (int i = 0; i < 4; i++)
            {
                Vector2 screenPt = RectTransformUtility.WorldToScreenPoint(cam, _worldCorners[i]);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(spaceRect, screenPt, null, out Vector2 localPt))
                {
                    continue;
                }
                if (localPt.x < minX) minX = localPt.x;
                if (localPt.y < minY) minY = localPt.y;
                if (localPt.x > maxX) maxX = localPt.x;
                if (localPt.y > maxY) maxY = localPt.y;
            }

            if (minX >= maxX || minY >= maxY)
            {
                localMin = Vector2.zero;
                localMax = Vector2.zero;
                return false;
            }

            localMin = new Vector2(minX - padding, minY - padding);
            localMax = new Vector2(maxX + padding, maxY + padding);
            return true;
        }

        private void ApplyScrimRect(RectTransform rect, float xMin, float yMin, float xMax, float yMax)
        {
            if (rect == null || _selfRect == null) return;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);

            float width = Mathf.Max(0f, xMax - xMin);
            float height = Mathf.Max(0f, yMax - yMin);
            rect.anchoredPosition = new Vector2((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f);
            rect.sizeDelta = new Vector2(width, height);
        }

        private void EnsureFingerSprites()
        {
            Sprite sprite = AssetLoader.Load<Sprite>(FingerSpriteResourceKey);
            if (sprite == null) return;

            ApplySpriteIfNull(movePointer, sprite);
            ApplySpriteIfNull(skillPointer, sprite);
            ApplySpriteIfNull(dodgePointer, sprite);
            ApplySpriteIfNull(healthLeftPointer, sprite);
            ApplySpriteIfNull(healthRightPointer, sprite);
            ApplySpriteIfNull(timerPointer, sprite);
        }

        private static void ApplySpriteIfNull(RectTransform ptr, Sprite sprite)
        {
            if (ptr == null || sprite == null) return;
            Image img = ptr.GetComponent<Image>();
            if (img != null && img.sprite == null)
            {
                img.sprite = sprite;
            }
        }

        private void CachePointerPositions()
        {
            if (_cachedBasePositions) return;
            _cachedBasePositions = true;

            if (movePointer != null) _moveBasePos = movePointer.anchoredPosition;
            if (skillPointer != null) _skillBasePos = skillPointer.anchoredPosition;
            if (dodgePointer != null) _dodgeBasePos = dodgePointer.anchoredPosition;
            if (healthLeftPointer != null) _hpLeftBasePos = healthLeftPointer.anchoredPosition;
            if (healthRightPointer != null) _hpRightBasePos = healthRightPointer.anchoredPosition;
            if (timerPointer != null) _timerBasePos = timerPointer.anchoredPosition;
        }

        private static void SetPointerActive(RectTransform pointer, bool active)
        {
            if (pointer != null && pointer.gameObject.activeSelf != active)
            {
                pointer.gameObject.SetActive(active);
            }
        }

        private static void AnimatePointer(RectTransform pointer, Vector2 basePos, float offsetY)
        {
            if (pointer != null && pointer.gameObject.activeSelf)
            {
                pointer.anchoredPosition = basePos + new Vector2(0f, offsetY);
            }
        }

        private static void HandleNextClicked()
        {
            ButtonAudioManager.PlayClick();
            WorldMessenger.Publisher.Scope<TutorialScope>()
                .Publish(new TutorialAdvanceRequestedMessage(), logger: WorldMessenger.QuietLogger);
        }

        private static void HandleSkipClicked()
        {
            ButtonAudioManager.PlayClick();
            WorldMessenger.Publisher.Scope<TutorialScope>()
                .Publish(new TutorialSkipRequestedMessage(), logger: WorldMessenger.QuietLogger);
        }
    }
}
