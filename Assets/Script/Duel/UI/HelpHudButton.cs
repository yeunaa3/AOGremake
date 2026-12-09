using AOG.Core.PubSub;
using AOG.Core.UI;
using UnityEngine.EventSystems;

namespace AOG.Duel
{
    /// <summary>Xác định nội dung hướng dẫn theo màn hình hiện tại (Menu, Skill, hoặc Bow).</summary>
    public enum HelpGuideTab
    {
        Menu = 0,
        Skill = 1,
        Bow = 2
    }

    /// <summary>
    /// Điều phối bật/tắt HelpGuideActivity và kiểm tra con trỏ có đang nằm trên UI Overlay hay không.
    /// Các nút (?) được đặt cứng trực tiếp trong từng Scene (Menu, Loadout).
    /// </summary>
    public static class HelpHudButton
    {
        public static void ToggleGuide(HelpGuideTab tab)
        {
            if (UIManager.HasInstance && (UIManager.Instance.IsAnyModalOpen || UIManager.Instance.WasClosedThisFrame))
            {
                return;
            }

            if (UIManager.HasInstance && UIManager.Instance.ActivityContainer != null &&
                UIManager.Instance.ActivityContainer.TryGet(HelpGuideActivity.ResourceKey, out _))
            {
                WorldMessenger.Publisher.Scope<UIScope>()
                    .Publish(new HideActivityMessage(HelpGuideActivity.ResourceKey, playAnimation: true),
                        logger: WorldMessenger.QuietLogger);
                return;
            }

            WorldMessenger.Publisher.Scope<UIScope>()
                .Publish(new ShowActivityMessage(HelpGuideActivity.ResourceKey, tab, playAnimation: true),
                    logger: WorldMessenger.QuietLogger);
        }

        public static void NotifyContextChanged(HelpGuideTab tab)
        {
            if (UIManager.HasInstance && UIManager.Instance.ActivityContainer != null &&
                UIManager.Instance.ActivityContainer.TryGet(HelpGuideActivity.ResourceKey, out _))
            {
                WorldMessenger.Publisher.Scope<TutorialScope>()
                    .Publish(new HelpGuideContextChangedMessage(tab), logger: WorldMessenger.QuietLogger);
            }
        }

        public static bool IsPointerOverUi()
        {
            if (UIManager.HasInstance && (UIManager.Instance.IsAnyModalOpen || UIManager.Instance.WasClosedThisFrame))
            {
                return true;
            }
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        }
    }
}
