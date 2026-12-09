using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AOG.Duel
{
    /// <summary>
    /// Ô thẻ bài UI Canvas (dùng Image + Button + TMP_Text) cho LoadedSkillPanel,
    /// SelectPlace, SkillGrid (ScrollRect), EquippedBowSlot và SkillDetail.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CanvasSkillCardSlot : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [Header("UI Images")]
        [SerializeField] private Button button;
        [SerializeField] private Image baseImage;
        [SerializeField] private Image frameSkillImage;
        [SerializeField] private Image iconImage;
        [SerializeField] private Image frameLevelImage;
        [SerializeField] private Image fillImage;
        [SerializeField] private Image levelBadgeImage;

        [Header("Base Sprites")]
        [SerializeField] private Sprite cardBaseSprite;
        [SerializeField] private Sprite emptyPlaceholderSprite;

        [Header("Texts")]
        [SerializeField] private TMP_Text levelText;
        [SerializeField] private TMP_Text progressText;

        private SkillData _skill;
        private BowData _bow;
        private int _slotIndex = -1;
        private bool _isSelected;
        private bool _isHovered;
        private Vector3 _baseScale = Vector3.one;
        private bool _baseScaleCaptured;

        public SkillData Skill => _skill;
        public BowData Bow => _bow;
        public int SlotIndex => _slotIndex;
        public bool IsSelected => _isSelected;

        public event Action<CanvasSkillCardSlot> Clicked;

        private void Awake()
        {
            ResolveHierarchy();
            if (!_baseScaleCaptured)
            {
                _baseScale = transform.localScale;
                _baseScaleCaptured = true;
            }
            if (button != null)
            {
                button.onClick.RemoveListener(HandleClick);
                button.onClick.AddListener(HandleClick);
            }
        }

        private void OnDisable()
        {
            _isHovered = false;
            if (_baseScaleCaptured) transform.localScale = _baseScale;
        }

        private void LateUpdate()
        {
            if (!_baseScaleCaptured) return;
            float mul = _isSelected ? 1.07f : (_isHovered ? 1.04f : 1f);
            Vector3 target = _baseScale * mul;
            if ((transform.localScale - target).sqrMagnitude > 0.00001f)
            {
                float t = 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime);
                transform.localScale = Vector3.Lerp(transform.localScale, target, t);
            }
        }

        public void OnPointerEnter(PointerEventData eventData) => _isHovered = true;
        public void OnPointerExit(PointerEventData eventData) => _isHovered = false;

        public void InitializeSlot(int index, TMP_FontAsset font = null)
        {
            _slotIndex = index;
            ResolveHierarchy();
            if (font != null)
            {
                if (levelText != null) levelText.font = font;
                if (progressText != null) progressText.font = font;
            }
            if (button != null)
            {
                button.onClick.RemoveListener(HandleClick);
                button.onClick.AddListener(HandleClick);
            }
        }

        public void SetupSkill(SkillData skill, int level, int cards, int requiredCards, SkillFrames frames, TMP_FontAsset font)
        {
            _skill = skill;
            _bow = null;
            ResolveHierarchy();

            if (skill == null)
            {
                Clear();
                return;
            }

            ApplyFilledVisual(
                skill.Icon,
                frames != null ? frames.Get(skill.Rarity) : null,
                level, cards, requiredCards, font);
        }

        public void SetupBow(BowData bow, int level, int cards, int requiredCards, BowFrames bowFrames, SkillFrames skillFrames, TMP_FontAsset font)
        {
            _bow = bow;
            _skill = null;
            ResolveHierarchy();

            if (bow == null)
            {
                Clear();
                return;
            }

            Sprite frameSprite = bowFrames != null ? bowFrames.Get(bow.Rarity, skillFrames) : null;
            if (frameSprite == null && skillFrames != null)
            {
                frameSprite = skillFrames.Get((SkillRarity)Mathf.Clamp((int)bow.Rarity, 0, 3));
            }

            Sprite bowIcon = bow.BowSprite != null ? bow.BowSprite : bow.Icon;
            ApplyFilledVisual(bowIcon, frameSprite, level, cards, requiredCards, font);
        }

        public void Clear()
        {
            _skill = null;
            _bow = null;
            ResolveHierarchy();

            if (baseImage != null)
            {
                if (emptyPlaceholderSprite != null) baseImage.sprite = emptyPlaceholderSprite;
                baseImage.color = Color.white;
                baseImage.enabled = true;
            }

            if (frameSkillImage != null) frameSkillImage.gameObject.SetActive(false);
            if (iconImage != null)
            {
                iconImage.sprite = null;
                iconImage.gameObject.SetActive(false);
            }
            if (frameLevelImage != null) frameLevelImage.gameObject.SetActive(false);
            if (fillImage != null) fillImage.gameObject.SetActive(false);
            if (levelBadgeImage != null) levelBadgeImage.gameObject.SetActive(false);
            if (levelText != null) levelText.gameObject.SetActive(false);
            if (progressText != null) progressText.gameObject.SetActive(false);
        }

        public void SetSelected(bool selected)
        {
            _isSelected = selected;
            if (baseImage != null)
            {
                baseImage.color = selected ? new Color(1f, 1f, 0.65f, 1f) : Color.white;
            }
        }

        private void ApplyFilledVisual(Sprite icon, Sprite frameSprite, int level, int cards, int requiredCards, TMP_FontAsset font)
        {
            if (baseImage != null)
            {
                if (cardBaseSprite != null) baseImage.sprite = cardBaseSprite;
                baseImage.color = _isSelected ? new Color(1f, 1f, 0.65f, 1f) : Color.white;
                baseImage.enabled = true;
            }

            if (frameSkillImage != null)
            {
                frameSkillImage.gameObject.SetActive(true);
                if (frameSprite != null) frameSkillImage.sprite = frameSprite;
            }

            if (iconImage != null)
            {
                iconImage.gameObject.SetActive(icon != null);
                iconImage.sprite = icon;
                iconImage.preserveAspect = true;
            }

            if (frameLevelImage != null) frameLevelImage.gameObject.SetActive(true);
            if (levelBadgeImage != null) levelBadgeImage.gameObject.SetActive(true);

            if (levelText != null)
            {
                levelText.gameObject.SetActive(true);
                if (font != null) levelText.font = font;
                levelText.text = level.ToString();
            }

            if (progressText != null)
            {
                progressText.gameObject.SetActive(true);
                if (font != null) progressText.font = font;
                bool isMax = requiredCards <= 0 || level >= 10;
                progressText.text = isMax ? "MAX" : $"{cards}/{requiredCards}";
            }

            if (fillImage != null)
            {
                float ratio = (requiredCards <= 0 || level >= 10) ? 1f : Mathf.Clamp01((float)cards / requiredCards);
                fillImage.gameObject.SetActive(ratio > 0f);
                fillImage.fillAmount = ratio;
                bool canUpgrade = requiredCards > 0 && cards >= requiredCards && level < 10;
                fillImage.color = canUpgrade ? new Color(0.25f, 0.92f, 0.35f, 1f) : new Color(0.18f, 0.72f, 1f, 1f);
            }
        }

        private void HandleClick()
        {
            Clicked?.Invoke(this);
        }

        private void ResolveHierarchy()
        {
            if (button == null) button = GetComponent<Button>();
            if (baseImage == null) baseImage = GetComponent<Image>();
            if (frameSkillImage == null) frameSkillImage = transform.Find("Frame skill")?.GetComponent<Image>();
            if (iconImage == null) iconImage = transform.Find("Frame skill/Icon")?.GetComponent<Image>();
            if (frameLevelImage == null) frameLevelImage = transform.Find("Frame")?.GetComponent<Image>();
            if (fillImage == null) fillImage = transform.Find("Frame/Fill")?.GetComponent<Image>();
            if (levelBadgeImage == null) levelBadgeImage = transform.Find("Frame/Level")?.GetComponent<Image>();
            if (levelText == null) levelText = transform.Find("Frame/Level/LevelText")?.GetComponent<TMP_Text>();
            if (progressText == null) progressText = transform.Find("Frame/ProgressText")?.GetComponent<TMP_Text>();
        }
    }
}
