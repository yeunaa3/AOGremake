using System;
using UnityEngine;
using UnityEngine.UI;

namespace AOG.Duel
{
    /// <summary>
    /// Thanh chọn Option trên UI Canvas (dùng cho 4 Set I-IV và tab Skill/Bow).
    /// </summary>
    public sealed class CanvasSetOptionBar : MonoBehaviour
    {
        [Serializable]
        public struct SlotVisual
        {
            public Button button;
            public GameObject activeBg;
            public GameObject activeIcon;
            public GameObject inactiveIcon;
        }

        [SerializeField] private SlotVisual[] slots;
        [SerializeField] private int selectedIndex;

        public int SelectedIndex => selectedIndex;
        public event Action<int> OptionSelected;

        private void Awake()
        {
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                int captured = i;
                if (slots[i].button != null)
                {
                    slots[i].button.onClick.RemoveAllListeners();
                    slots[i].button.onClick.AddListener(() =>
                    {
                        ButtonAudioManager.PlayClick();
                        Select(captured, notify: true);
                    });
                }
            }
            ApplyVisuals();
        }

        public void Select(int index, bool notify)
        {
            if (slots == null || slots.Length == 0) return;
            int clamped = Mathf.Clamp(index, 0, slots.Length - 1);
            bool changed = selectedIndex != clamped;
            selectedIndex = clamped;
            ApplyVisuals();
            if (notify && changed)
            {
                OptionSelected?.Invoke(selectedIndex);
            }
            else if (notify && !changed)
            {
                // Vẫn phát sự kiện nếu người chơi nhấn lại tab hiện tại khi cần đồng bộ
                OptionSelected?.Invoke(selectedIndex);
            }
        }

        private void ApplyVisuals()
        {
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                bool active = (i == selectedIndex);
                if (slots[i].activeBg != null) slots[i].activeBg.SetActive(active);
                if (slots[i].activeIcon != null) slots[i].activeIcon.SetActive(active);
                if (slots[i].inactiveIcon != null) slots[i].inactiveIcon.SetActive(!active);
            }
        }
    }
}
