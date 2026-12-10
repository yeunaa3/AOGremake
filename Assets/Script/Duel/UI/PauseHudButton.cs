using AOG.Core.PubSub;
using AOG.Core.UI;
using UnityEngine;
using UnityEngine.UI;
using ZBase.Foundation.PubSub;

namespace AOG.Duel
{
    /// <summary>
    /// Nút Dừng (||) hiển thị ở phía trên-giữa (cao hơn đồng hồ) trong 2 màn chơi.
    /// Bấm vào sẽ phát ShowModalMessage mở SettingsModal kèm nút Tiếp tục / Về Menu.
    /// </summary>
    public sealed class PauseHudButton : MonoBehaviour
    {
        public const string ResourceKey = "UI/PauseButtonHUD";
        public const string SettingsModalResourceKey = "UI/SettingsModal";

        [SerializeField] private Button pauseButton;

        private ISubscription _matchStateSub;

        private void Awake()
        {
            if (pauseButton == null) pauseButton = GetComponent<Button>();
            if (pauseButton != null)
            {
                RoundIconButton.Apply(pauseButton, 64f, 1.0f);
                pauseButton.onClick.AddListener(HandlePauseClicked);
            }

            _matchStateSub = WorldMessenger.Subscriber.Scope<GameplayScope>().Subscribe<MatchStateChangedMessage>(OnMatchStateChanged);
        }

        private void OnDestroy()
        {
            _matchStateSub?.Dispose();
            _matchStateSub = null;
        }

        private void OnMatchStateChanged(MatchStateChangedMessage msg)
        {
            bool visible = (msg.State == GameState.Countdown || msg.State == GameState.Playing) && IsPauseAllowed();
            gameObject.SetActive(visible);
        }

        /// <summary>PVP (1 máy hoặc online) phải đánh đến cùng nên không có nút Dừng; PVE và Tutorial thì có.</summary>
        public static bool IsPauseAllowed() => !GameModeManager.IsPVP && !GameModeManager.IsOnline;

        private static void HandlePauseClicked()
        {
            if (UIManager.HasInstance && UIManager.Instance.IsAnyModalOpen) return;
            WorldMessenger.Publisher.Scope<UIScope>()
                .Publish(new ShowModalMessage(SettingsModalResourceKey, true), logger: WorldMessenger.QuietLogger);
        }
    }
}
