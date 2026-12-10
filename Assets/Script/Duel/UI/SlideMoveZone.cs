using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AOG.Duel
{
    /// <summary>
    /// Vung cham lien tuc cho nut di chuyen: nhan hoac luot tay qua trai/phai
    /// ma khong can nhac ngon tay len de doi huong.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SlideMoveZone : MonoBehaviour,
        IPointerDownHandler,
        IDragHandler,
        IPointerUpHandler,
        IInitializePotentialDragHandler
    {
        [SerializeField] private TouchInput input;
        [SerializeField] private RectTransform leftVisual;
        [SerializeField] private RectTransform rightVisual;
        [SerializeField] private float pressedScale = 0.9f;
        [SerializeField] private float pressSpeed = 25f;

        private RectTransform _rectTransform;
        private int _activePointerId = -1;
        private int _direction; // -1 = Left, 0 = None, 1 = Right
        private Vector3 _leftBaseScale = Vector3.one;
        private Vector3 _rightBaseScale = Vector3.one;

        public void Bind(TouchInput touchInput, RectTransform leftChild, RectTransform rightChild)
        {
            input = touchInput;
            if (leftChild != null)
            {
                leftVisual = leftChild;
                _leftBaseScale = Vector3.one;
                DisableChildButtonInterference(leftChild);
            }
            if (rightChild != null)
            {
                rightVisual = rightChild;
                _rightBaseScale = Vector3.one;
                DisableChildButtonInterference(rightChild);
            }

            Image zoneImage = GetComponent<Image>();
            if (zoneImage != null)
            {
                zoneImage.raycastTarget = true;
            }
        }

        private void Awake()
        {
            _rectTransform = transform as RectTransform;
            if (leftVisual != null)
            {
                _leftBaseScale = Vector3.one;
                DisableChildButtonInterference(leftVisual);
            }
            if (rightVisual != null)
            {
                _rightBaseScale = Vector3.one;
                DisableChildButtonInterference(rightVisual);
            }
        }

        private void OnDisable()
        {
            ReleaseAll();
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            if (eventData != null)
            {
                eventData.useDragThreshold = false;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData == null) return;
            if (_activePointerId != -1 && _activePointerId != eventData.pointerId) return;

            _activePointerId = eventData.pointerId;
            UpdateDirection(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData == null || eventData.pointerId != _activePointerId) return;
            UpdateDirection(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData == null || eventData.pointerId != _activePointerId) return;
            ReleaseAll();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime * pressSpeed;
            if (leftVisual != null)
            {
                Vector3 target = _direction < 0 ? _leftBaseScale * pressedScale : _leftBaseScale;
                leftVisual.localScale = Vector3.Lerp(leftVisual.localScale, target, dt);
            }
            if (rightVisual != null)
            {
                Vector3 target = _direction > 0 ? _rightBaseScale * pressedScale : _rightBaseScale;
                rightVisual.localScale = Vector3.Lerp(rightVisual.localScale, target, dt);
            }
        }

        private void UpdateDirection(PointerEventData eventData)
        {
            if (_rectTransform == null) _rectTransform = transform as RectTransform;
            if (_rectTransform == null) return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _rectTransform,
                    eventData.position,
                    eventData.pressEventCamera,
                    out Vector2 localPoint))
            {
                return;
            }

            float centerX = _rectTransform.rect.center.x;
            int nextDirection = localPoint.x <= centerX ? -1 : 1;
            if (nextDirection == _direction) return;

            _direction = nextDirection;
            ApplyMovementInput(_direction);
        }

        private void ReleaseAll()
        {
            _activePointerId = -1;
            _direction = 0;
            ApplyMovementInput(0);

            if (leftVisual != null) leftVisual.localScale = _leftBaseScale;
            if (rightVisual != null) rightVisual.localScale = _rightBaseScale;
        }

        private void ApplyMovementInput(int dir)
        {
            if (input == null) return;
            input.SetLeftHeld(dir < 0);
            input.SetRightHeld(dir > 0);
        }

        private static void DisableChildButtonInterference(RectTransform child)
        {
            if (child == null) return;

            MobileButton legacyBtn = child.GetComponent<MobileButton>();
            if (legacyBtn != null)
            {
                legacyBtn.enabled = false;
            }

            Button uiBtn = child.GetComponent<Button>();
            if (uiBtn != null)
            {
                // Khong dat interactable = false: ColorTint se nhuom nut sang mau "disabled" (toi xam).
                // Tat transition + tra mau ve trang, roi tat component de khong gay nhieu input.
                uiBtn.transition = Selectable.Transition.None;
                if (uiBtn.targetGraphic != null)
                {
                    uiBtn.targetGraphic.CrossFadeColor(Color.white, 0f, true, true);
                }
                uiBtn.enabled = false;
            }

            foreach (Graphic g in child.GetComponentsInChildren<Graphic>(true))
            {
                g.CrossFadeColor(Color.white, 0f, true, true);
            }

            foreach (Graphic g in child.GetComponentsInChildren<Graphic>(true))
            {
                g.raycastTarget = false;
            }
        }
    }
}
