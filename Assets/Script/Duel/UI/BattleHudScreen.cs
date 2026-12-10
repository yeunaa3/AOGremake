using AOG.Core.UI;
using UnityEngine;
using UnityEngine.UI;

namespace AOG.Duel
{
    /// <summary>
    /// Màn hình HUD trận đấu (Prefabs: Assets/Resources/UI/BattleHudScreen.prefab)
    /// chạy trong ngăn Screens của Core UIManager. Dùng chung cho cả Map 1 lẫn Map 2.
    /// </summary>
    public sealed class BattleHudScreen : BaseScreen
    {
        public const string ResourceKey = "UI/BattleHudScreen";

        public sealed class Data
        {
            public GameManager MatchManager { get; }

            public Data(GameManager matchManager)
            {
                MatchManager = matchManager;
            }
        }

        [Header("Thanh máu")]
        [SerializeField] private HealthUI playerHealthBar;
        [SerializeField] private HealthUI enemyHealthBar;

        [Header("Điều khiển chiến đấu")]
        [SerializeField] private RectTransform moveButtonRoot;
        [SerializeField] private RectTransform skillBarP1Root;

        [Header("Đếm ngược, Đồng hồ & Kết thúc trận")]
        [SerializeField] private RectTransform timerDigitsContainer;
        [SerializeField] private Image countdownImage;
        [SerializeField] private RectTransform matchEndResultContainer;
        [SerializeField] private PauseHudButton pauseButton;
        [SerializeField] private CountdownDisplayUI countdownDisplay;
        [SerializeField] private MatchTimerDisplayUI matchTimerDisplay;
        [SerializeField] private MatchEndPresentationUI matchEndPresentation;

        private RectTransform skillBarP2Root;
        private GameManager _matchManager;

        protected override void Awake()
        {
            base.Awake();
            ResolveChildReferences();
        }

        public override void OnInitialize(object data)
        {
            base.OnInitialize(data);
            ResolveChildReferences();

            if (data is Data initData && initData.MatchManager != null)
            {
                BindMatch(initData.MatchManager);
            }
        }

        public override void OnShow()
        {
            base.OnShow();
            if (_matchManager != null)
            {
                BindMatch(_matchManager);
            }
        }

        public void BindMatch(GameManager matchManager)
        {
            _matchManager = matchManager;
            ResolveChildReferences();

            RestoreBaseHudVisibility();

            if (matchEndPresentation != null)
            {
                matchEndPresentation.BindMatch(matchManager, transform);
                matchEndPresentation.ResetPresentation();
            }
            if (countdownDisplay != null)
            {
                countdownDisplay.BindMatch(matchManager, countdownImage);
            }
            if (matchTimerDisplay != null)
            {
                matchTimerDisplay.BindMatch(matchManager, timerDigitsContainer);
            }

            if (matchManager == null) return;

            PlayerController p1 = matchManager.PlayerOne;
            PlayerController p2 = matchManager.PlayerTwo;

            if (playerHealthBar != null)
            {
                playerHealthBar.gameObject.SetActive(true);
                playerHealthBar.Bind(p1 != null ? p1.GetComponent<PlayerStats>() : null);
            }

            if (enemyHealthBar != null)
            {
                enemyHealthBar.gameObject.SetActive(true);
                enemyHealthBar.Bind(p2 != null ? p2.GetComponent<PlayerStats>() : null);
            }

            ConfigureControls(GameModeManager.IsPVP, p1, p2);
        }

        private void RestoreBaseHudVisibility()
        {
            if (matchEndResultContainer != null)
            {
                matchEndResultContainer.gameObject.SetActive(false);
            }
            if (countdownImage != null)
            {
                countdownImage.gameObject.SetActive(false);
            }
            if (timerDigitsContainer != null)
            {
                timerDigitsContainer.gameObject.SetActive(true);
            }
            if (pauseButton != null)
            {
                pauseButton.gameObject.SetActive(PauseHudButton.IsPauseAllowed());
            }
            Transform helpT = transform.Find("HelpButton");
            if (helpT != null)
            {
                helpT.gameObject.SetActive(true);
                RoundIconButton.Apply(helpT.GetComponent<Button>(), 96f, 1.12f);
                MenuScreen.ApplyHelpButtonStyle(helpT.GetComponent<Button>());
            }
        }

        private void ConfigureControls(bool isPvp, PlayerController p1, PlayerController p2)
        {
            const float ControlScale = 1.5f;
            RectTransform rootRect = transform as RectTransform;
            float canvasWidth = rootRect != null && rootRect.rect.width > 100f ? rootRect.rect.width : 1920f;

            if (moveButtonRoot != null)
            {
                moveButtonRoot.anchorMin = Vector2.zero;
                moveButtonRoot.anchorMax = Vector2.zero;
                moveButtonRoot.localScale = Vector3.one * ControlScale;
                moveButtonRoot.anchoredPosition = new Vector2(315f, 135f);
                moveButtonRoot.gameObject.SetActive(!isPvp);
                TouchInput p1Touch = p1 != null ? p1.GetComponent<TouchInput>() : null;
                BindSlideMoveZone(moveButtonRoot, p1Touch);
            }

            if (skillBarP1Root == null) return;
            skillBarP1Root.gameObject.SetActive(true);
            if (isPvp)
            {
                float barWidth = skillBarP1Root.rect.width > 100f ? skillBarP1Root.rect.width : 750f;
                float pvpScale = Mathf.Min(ControlScale, (canvasWidth - 60f) / (2f * barWidth));
                float xOffset = barWidth * pvpScale * 0.5f + 16f;
                float yOffset = 110f * pvpScale;

                skillBarP1Root.anchorMin = Vector2.zero;
                skillBarP1Root.anchorMax = Vector2.zero;
                skillBarP1Root.localScale = Vector3.one * pvpScale;
                skillBarP1Root.anchoredPosition = new Vector2(xOffset, yOffset);
            }
            else
            {
                skillBarP1Root.anchorMin = Vector2.right;
                skillBarP1Root.anchorMax = Vector2.right;
                skillBarP1Root.localScale = Vector3.one * ControlScale;
                skillBarP1Root.anchoredPosition = new Vector2(-585f, 165f);
            }

            BindSkillBar(skillBarP1Root, p1);

            if (skillBarP2Root == null)
            {
                Transform existingP2 = transform.Find("Skill Bar P2");
                if (existingP2 != null) skillBarP2Root = existingP2 as RectTransform;
            }

            if (isPvp)
            {
                if (skillBarP2Root == null)
                {
                    GameObject p2Obj = Instantiate(skillBarP1Root.gameObject, transform);
                    p2Obj.name = "Skill Bar P2";
                    skillBarP2Root = p2Obj.GetComponent<RectTransform>();
                }
                if (skillBarP2Root != null)
                {
                    float barWidth = skillBarP2Root.rect.width > 100f ? skillBarP2Root.rect.width : 750f;
                    float pvpScale = Mathf.Min(ControlScale, (canvasWidth - 60f) / (2f * barWidth));
                    float xOffset = barWidth * pvpScale * 0.5f + 16f;
                    float yOffset = 110f * pvpScale;

                    skillBarP2Root.gameObject.SetActive(true);
                    skillBarP2Root.anchorMin = Vector2.right;
                    skillBarP2Root.anchorMax = Vector2.right;
                    skillBarP2Root.localScale = Vector3.one * pvpScale;
                    skillBarP2Root.anchoredPosition = new Vector2(-xOffset, yOffset);
                    BindSkillBar(skillBarP2Root, p2);
                }
            }
            else if (skillBarP2Root != null)
            {
                skillBarP2Root.gameObject.SetActive(false);
            }
        }

        private static void BindSlideMoveZone(RectTransform moveRoot, TouchInput touchInput)
        {
            if (moveRoot == null) return;

            SlideMoveZone zone = moveRoot.GetComponent<SlideMoveZone>();
            if (zone == null)
            {
                zone = moveRoot.gameObject.AddComponent<SlideMoveZone>();
            }

            RectTransform leftChild = moveRoot.Find("LeftB") as RectTransform;
            RectTransform rightChild = moveRoot.Find("RightB") as RectTransform;
            zone.Bind(touchInput, leftChild, rightChild);
        }

        private static void BindSkillBar(RectTransform barRoot, PlayerController owner)
        {
            if (barRoot == null) return;

            foreach (CooldownUI cd in barRoot.GetComponentsInChildren<CooldownUI>(true))
            {
                cd.gameObject.SetActive(true);
                cd.BindCharacter(owner);
            }

            KeyInput keyIn = owner != null ? owner.GetComponent<KeyInput>() : null;
            TouchInput touchIn = owner != null ? owner.GetComponent<TouchInput>() : null;
            foreach (MobileButton mb in barRoot.GetComponentsInChildren<MobileButton>(true))
            {
                mb.BindInputs(keyIn, touchIn);
            }
        }

        private void ResolveChildReferences()
        {
            if (playerHealthBar == null) playerHealthBar = transform.Find("PlayerHealthBar")?.GetComponent<HealthUI>();
            if (enemyHealthBar == null) enemyHealthBar = transform.Find("EnemyHealthBar")?.GetComponent<HealthUI>();
            if (moveButtonRoot == null) moveButtonRoot = transform.Find("MoveButton") as RectTransform;
            if (skillBarP1Root == null) skillBarP1Root = transform.Find("Skill Bar") as RectTransform;
            if (timerDigitsContainer == null) timerDigitsContainer = transform.Find("MatchTimerDigitsContainer") as RectTransform;
            if (countdownImage == null) countdownImage = transform.Find("CountdownDisplayImage")?.GetComponent<Image>();
            if (matchEndResultContainer == null) matchEndResultContainer = transform.Find("MatchEndResultUI") as RectTransform;
            if (pauseButton == null) pauseButton = transform.Find("PauseButtonHUD")?.GetComponent<PauseHudButton>();
            if (countdownDisplay == null) countdownDisplay = GetComponent<CountdownDisplayUI>();
            if (matchTimerDisplay == null) matchTimerDisplay = GetComponent<MatchTimerDisplayUI>();
            if (matchEndPresentation == null) matchEndPresentation = GetComponent<MatchEndPresentationUI>();
        }
    }
}
