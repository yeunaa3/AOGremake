using System.Collections.Generic;
using AOG.Core.PubSub;
using AOG.Core.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using ZBase.Foundation.PubSub;

namespace AOG.Duel
{
    public sealed class GameUI : MonoBehaviour
    {
        [SerializeField] private GameManager matchManager;
        [SerializeField] private TMP_Text countdownText;
        [SerializeField] private TMP_Text timerText;
        [SerializeField] private GameObject resultPanel;
        [SerializeField] private TMP_Text resultText;
        [SerializeField] private PlayerController localPlayer;

        private readonly List<ISubscription> subscriptions = new();
        private GameState currentState = GameState.Waiting;
        private bool suppressLegacyCountdown;
        private bool suppressLegacyTimer;
        private bool suppressLegacyResult;

        private void OnEnable()
        {
            var gameSub = WorldMessenger.Subscriber.Scope<GameplayScope>();
            subscriptions.Add(gameSub.Subscribe<MatchStateChangedMessage>(msg => HandleStateChanged(msg.State)));
            subscriptions.Add(gameSub.Subscribe<MatchCountdownChangedMessage>(msg => HandleCountdownChanged(msg.Remaining)));
            subscriptions.Add(gameSub.Subscribe<MatchTimeChangedMessage>(msg => HandleTimeChanged(msg.Remaining)));
            subscriptions.Add(gameSub.Subscribe<MatchFinishedMessage>(msg => HandleMatchFinished(msg.Winner)));
            if (resultPanel != null) resultPanel.SetActive(false);
            RefreshLegacyUiSuppression();
        }

        private void Start()
        {
            RefreshLegacyUiSuppression();
        }

        private void OnDisable()
        {
            for (int i = 0; i < subscriptions.Count; i++) subscriptions[i]?.Dispose();
            subscriptions.Clear();
        }

        /// <summary>
        /// Nếu Scene đã có UI sprite mới (CountdownDisplayUI, MatchTimerDisplayUI, MatchEndPresentationUI),
        /// tự động tắt các Text/Panel TMP cũ của GameUI để tránh bị hiển thị 2 lần chồng lên nhau.
        /// </summary>
        private void RefreshLegacyUiSuppression()
        {
            if (!suppressLegacyCountdown && FindFirstObjectByType<CountdownDisplayUI>(FindObjectsInactive.Include) != null)
            {
                suppressLegacyCountdown = true;
            }
            if (suppressLegacyCountdown && countdownText != null && countdownText.gameObject.activeSelf)
            {
                countdownText.gameObject.SetActive(false);
            }

            if (!suppressLegacyTimer && FindFirstObjectByType<MatchTimerDisplayUI>(FindObjectsInactive.Include) != null)
            {
                suppressLegacyTimer = true;
            }
            if (suppressLegacyTimer && timerText != null && timerText.gameObject.activeSelf)
            {
                timerText.gameObject.SetActive(false);
            }

            if (!suppressLegacyResult && FindFirstObjectByType<MatchEndPresentationUI>(FindObjectsInactive.Include) != null)
            {
                suppressLegacyResult = true;
            }
            if (suppressLegacyResult && resultPanel != null && resultPanel.activeSelf)
            {
                resultPanel.SetActive(false);
            }
        }

        private void HandleStateChanged(GameState state)
        {
            currentState = state;
            RefreshLegacyUiSuppression();
            if (suppressLegacyCountdown) return;

            if (countdownText != null)
            {
                countdownText.gameObject.SetActive(state == GameState.Countdown);
            }
        }

        private void HandleCountdownChanged(float remaining)
        {
            RefreshLegacyUiSuppression();
            if (suppressLegacyCountdown) return;

            if (countdownText != null) countdownText.text = Mathf.CeilToInt(remaining).ToString();
        }

        private void HandleTimeChanged(float remaining)
        {
            RefreshLegacyUiSuppression();
            if (suppressLegacyTimer || timerText == null) return;

            int seconds = Mathf.CeilToInt(remaining);
            timerText.text = $"{seconds / 60:00}:{seconds % 60:00}";
        }

        private void HandleMatchFinished(PlayerController winner)
        {
            RefreshLegacyUiSuppression();
            if (suppressLegacyResult) return;

            if (resultPanel != null) resultPanel.SetActive(true);
            if (resultText == null) return;

            if (winner == null) resultText.text = "HÒA";
            else if (winner == localPlayer) resultText.text = "CHIẾN THẮNG";
            else resultText.text = "THẤT BẠI";
        }

        private void Update()
        {
            if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;

            if (UIManager.HasInstance && (UIManager.Instance.IsAnyModalOpen || UIManager.Instance.WasClosedThisFrame))
            {
                return;
            }

            if (currentState == GameState.Finished)
            {
                ReturnToMenu();
            }
            else if (PauseHudButton.IsPauseAllowed())
            {
                WorldMessenger.Publisher.Scope<UIScope>()
                    .Publish(new ShowModalMessage(PauseHudButton.SettingsModalResourceKey, true), logger: WorldMessenger.QuietLogger);
            }
        }

        public void ReturnToMenu()
        {
            StageController stage = StageController.HasInstance
                ? StageController.Instance
                : StageController.EnsureRuntimeInstance(bootStartScreen: false);
            stage.ReturnToMenu();
        }
    }
}
