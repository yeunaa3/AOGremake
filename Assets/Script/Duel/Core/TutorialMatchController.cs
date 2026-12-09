using System.Collections.Generic;
using AOG.Core.PubSub;
using AOG.Core.UI;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using ZBase.Foundation.PubSub;

namespace AOG.Duel
{
    /// <summary>
    /// Điều khiển kịch bản Hướng dẫn tân thủ 4 bước trong màn Map1:
    /// 1. Di chuyển & Tự bắn -> 2. Kỹ năng (Skill) -> 3. Né tên -> 4. Thanh máu, Đồng hồ 90s & Tạm dừng.
    /// Tự động đóng băng trận đấu (Time.timeScale = 0) chờ người chơi bấm đúng thao tác rồi mới chạy tiếp.
    /// </summary>
    public sealed class TutorialMatchController : MonoBehaviour
    {
        private enum StepPhase
        {
            WaitingFrozen,
            Demonstrating,
            CompletedPause
        }

        private const int TotalSteps = 4;
        private const float RequiredMoveSeconds = 0.45f;
        private const float SkillDemoSeconds = 1.15f;
        private const float AutoAdvanceDelay = 0.9f;
        private const float EnemyShotInterval = 2.0f;
        private const float FreezeArrowProgress = 0.42f;

        private GameManager _gameManager;
        private PlayerController _playerOne;
        private PlayerController _playerTwo;
        private AutoShoot _p1AutoShoot;
        private AutoShoot _p2AutoShoot;
        private TouchInput _p1TouchInput;

        private readonly List<ISubscription> _subscriptions = new();
        private readonly HashSet<Arrow> _trackedEnemyArrows = new();
        private readonly List<Arrow> _finishedArrowsBuffer = new();

        private int _stepIndex;
        private StepPhase _phase;
        private bool _goalCompleted;
        private bool _movedDuringDodge;
        private bool _arrowFreezeTriggered;
        private float _moveHoldTimer;
        private float _skillDemoTimer;
        private float _enemyShotTimer;
        private float _autoAdvanceTimer;
        private int _lastPlayerHp;

        public void Initialize(GameManager gameManager, PlayerController playerOne, PlayerController playerTwo, string menuSceneName = "Menu")
        {
            _gameManager = gameManager;
            _playerOne = playerOne;
            _playerTwo = playerTwo;

            if (_playerOne != null)
            {
                _p1AutoShoot = _playerOne.GetComponent<AutoShoot>();
                _p1TouchInput = _playerOne.GetComponent<TouchInput>();
            }
            if (_playerTwo != null)
            {
                _p2AutoShoot = _playerTwo.GetComponent<AutoShoot>();
            }

            SubscribeMessages();
            EnterStep(0);

            TutorialStepUpdatedMessage initial = BuildStepMessage();
            WorldMessenger.Publisher.Scope<UIScope>()
                .Publish(new ShowActivityMessage(TutorialActivity.ResourceKey, initial, playAnimation: false, loadAsync: false),
                    logger: WorldMessenger.QuietLogger);
        }

        private void OnDestroy()
        {
            Time.timeScale = 1f;
            for (int i = 0; i < _subscriptions.Count; i++)
            {
                _subscriptions[i]?.Dispose();
            }
            _subscriptions.Clear();
        }

        private void SubscribeMessages()
        {
            for (int i = 0; i < _subscriptions.Count; i++) _subscriptions[i]?.Dispose();
            _subscriptions.Clear();

            var tutSub = WorldMessenger.Subscriber.Scope<TutorialScope>();
            _subscriptions.Add(tutSub.Subscribe<TutorialAdvanceRequestedMessage>(HandleAdvanceRequested));
            _subscriptions.Add(tutSub.Subscribe<TutorialSkipRequestedMessage>(HandleSkipRequested));
        }

        private void Update()
        {
            if (_playerOne == null || _playerTwo == null) return;
            if (UIManager.HasInstance && UIManager.Instance.IsAnyModalOpen) return;

            SyncTimeScaleWithPhase();
            KeepParticipantsHealthy();

            if (_phase == StepPhase.CompletedPause)
            {
                if (_stepIndex < TotalSteps - 1)
                {
                    _autoAdvanceTimer -= Time.unscaledDeltaTime;
                    if (_autoAdvanceTimer <= 0f)
                    {
                        EnterStep(_stepIndex + 1);
                    }
                }
                return;
            }

            switch (_stepIndex)
            {
                case 0:
                    TickMoveStep();
                    break;
                case 1:
                    TickSkillStep();
                    break;
                case 2:
                    TickDodgeStep();
                    break;
            }
        }

        private void EnterStep(int index)
        {
            _stepIndex = Mathf.Clamp(index, 0, TotalSteps - 1);
            _goalCompleted = _stepIndex == 3;
            _moveHoldTimer = 0f;
            _skillDemoTimer = 0f;
            _enemyShotTimer = 0.25f;
            _autoAdvanceTimer = 0f;
            _movedDuringDodge = false;
            _arrowFreezeTriggered = false;
            _trackedEnemyArrows.Clear();
            _lastPlayerHp = _playerOne != null && _playerOne.Stats != null ? _playerOne.Stats.Hp : 0;

            if (_p1AutoShoot != null)
            {
                _p1AutoShoot.ResetAttack();
                _p1AutoShoot.enabled = (_stepIndex == 2);
            }
            if (_p2AutoShoot != null)
            {
                _p2AutoShoot.ResetAttack();
                _p2AutoShoot.enabled = false;
            }

            if (_stepIndex <= 1)
            {
                if (_playerOne != null && _playerOne.Action != null && _playerOne.Action.State == ActionState.UsingSkill)
                {
                    _playerOne.Action.EndSkillFromClip();
                }
                ResetAllPlayerSkillCooldowns();
                if (_stepIndex == 1 && _p1TouchInput != null)
                {
                    _ = _p1TouchInput.ReadCommand();
                }
            }

            // Bước 1, 2, 4 đóng băng ngay khi vào để chờ người chơi thao tác/đọc;
            // Bước 3 cho game chạy để địch bắn tên bay tới gần rồi mới đóng băng chờ người chơi né.
            SetPhase(_stepIndex == 2 ? StepPhase.Demonstrating : StepPhase.WaitingFrozen);
            PublishStepUpdate();
        }

        private void SetPhase(StepPhase nextPhase)
        {
            _phase = nextPhase;
            SyncTimeScaleWithPhase();
        }

        private void SyncTimeScaleWithPhase()
        {
            float targetScale = _phase == StepPhase.WaitingFrozen ? 0f : 1f;
            if (!Mathf.Approximately(Time.timeScale, targetScale))
            {
                Time.timeScale = targetScale;
            }
        }

        private void TickMoveStep()
        {
            if (_phase == StepPhase.WaitingFrozen)
            {
                if (IsMoveInputPressed())
                {
                    SetPhase(StepPhase.Demonstrating);
                    PublishStepUpdate();
                }
                return;
            }

            if (_playerOne.Move != null && (_playerOne.Move.Moving || IsMoveInputPressed()))
            {
                _moveHoldTimer += Time.unscaledDeltaTime;
                if (_moveHoldTimer >= RequiredMoveSeconds)
                {
                    MarkStepGoalCompleted();
                }
            }
        }

        private void TickSkillStep()
        {
            if (_phase == StepPhase.WaitingFrozen)
            {
                if (TryDetectSkillInput(out int pressedSlot))
                {
                    if (_p1TouchInput != null && pressedSlot >= 0)
                    {
                        _p1TouchInput.PressSkill(pressedSlot);
                    }
                    _skillDemoTimer = 0f;
                    SetPhase(StepPhase.Demonstrating);
                    PublishStepUpdate();
                }
                return;
            }

            _skillDemoTimer += Time.unscaledDeltaTime;
            bool skillActive = _playerOne.Action != null && _playerOne.Action.State == ActionState.UsingSkill;
            if (_skillDemoTimer >= SkillDemoSeconds || (!skillActive && _skillDemoTimer >= 0.45f))
            {
                MarkStepGoalCompleted();
            }
        }

        private void TickDodgeStep()
        {
            if (_phase == StepPhase.WaitingFrozen)
            {
                if (IsMoveInputPressed())
                {
                    _movedDuringDodge = true;
                    SetPhase(StepPhase.Demonstrating);
                    PublishStepUpdate();
                }
                return;
            }

            if (IsMoveInputPressed() || (_playerOne.Move != null && _playerOne.Move.Moving))
            {
                _movedDuringDodge = true;
            }

            // Theo dõi mũi tên địch đang bay tới
            foreach (Arrow arrow in PlayerController.AllActiveArrows)
            {
                if (arrow == null || !arrow.IsFlying || arrow.IsStuckInGround || arrow.Owner != _playerTwo) continue;

                _trackedEnemyArrows.Add(arrow);

                // Đóng băng game ngay khi mũi tên bay gần tới người chơi nếu chưa bấm né
                if (!_arrowFreezeTriggered && !_movedDuringDodge &&
                    arrow.PathLength > 0.1f && arrow.TraveledDistance >= arrow.PathLength * FreezeArrowProgress)
                {
                    _arrowFreezeTriggered = true;
                    SetPhase(StepPhase.WaitingFrozen);
                    PublishStepUpdate();
                    return;
                }
            }

            if (_playerOne.Stats != null && _playerOne.Stats.Hp < _lastPlayerHp)
            {
                // Nếu vừa trúng tên thì reset để thử né phát kế tiếp
                _movedDuringDodge = false;
                _arrowFreezeTriggered = false;
                _lastPlayerHp = _playerOne.Stats.Hp;
            }

            _finishedArrowsBuffer.Clear();
            foreach (Arrow arrow in _trackedEnemyArrows)
            {
                if (arrow == null || !arrow.IsFlying || arrow.IsStuckInGround || !arrow.gameObject.activeInHierarchy)
                {
                    _finishedArrowsBuffer.Add(arrow);
                }
            }

            for (int i = 0; i < _finishedArrowsBuffer.Count; i++)
            {
                _trackedEnemyArrows.Remove(_finishedArrowsBuffer[i]);

                bool noHit = _playerOne.Stats == null || _playerOne.Stats.Hp >= _lastPlayerHp;
                if (!_goalCompleted && _movedDuringDodge && noHit)
                {
                    MarkStepGoalCompleted();
                    return;
                }

                _movedDuringDodge = false;
                _arrowFreezeTriggered = false;
            }

            if (_playerOne.Stats != null)
            {
                _lastPlayerHp = _playerOne.Stats.Hp;
            }

            // Địch bắn tên đều đặn trong bước tập né khi chưa có tên nào đang bay
            if (_trackedEnemyArrows.Count == 0)
            {
                _enemyShotTimer -= Time.deltaTime;
                if (_enemyShotTimer <= 0f && _playerTwo.Alive && _playerTwo.Action != null && _playerTwo.Action.Ready)
                {
                    if (_playerTwo.Action.Attack())
                    {
                        _enemyShotTimer = EnemyShotInterval;
                    }
                }
            }
        }

        private bool IsMoveInputPressed()
        {
            if (_p1TouchInput != null && _p1TouchInput.IsMoveHeld) return true;
            Keyboard kb = Keyboard.current;
            if (kb == null) return false;

            Key left = KeybindingManager.GetMoveLeft(0);
            Key right = KeybindingManager.GetMoveRight(0);
            bool leftDown = left != Key.None && kb[left].isPressed;
            bool rightDown = right != Key.None && kb[right].isPressed;
            return leftDown || rightDown;
        }

        private bool TryDetectSkillInput(out int keyboardSlot)
        {
            if (_p1TouchInput != null && _p1TouchInput.TryPeekSkill(out _))
            {
                // TouchInput đã tự giữ slot từ MobileButton.OnPointerDown
                keyboardSlot = -1;
                return true;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                for (int slot = 0; slot < 5; slot++)
                {
                    Key key = KeybindingManager.GetSkill(0, slot);
                    if (key != Key.None && kb[key].wasPressedThisFrame && IsSkillSlotReady(slot))
                    {
                        keyboardSlot = slot;
                        return true;
                    }
                }
            }

            keyboardSlot = -1;
            return false;
        }

        private bool IsSkillSlotReady(int slot)
        {
            if (_playerOne == null || _playerOne.Action == null) return false;
            SkillData skill = _playerOne.Action.GetSkill(slot);
            return skill != null && !skill.Passive && _playerOne.Action.GetSkillCooldownRemaining(slot) <= 0f;
        }

        private void ResetAllPlayerSkillCooldowns()
        {
            if (_playerOne == null || _playerOne.Action == null) return;
            for (int i = 0; i < 5; i++)
            {
                _playerOne.Action.ResetSkillCooldown(i);
            }
        }

        private void KeepParticipantsHealthy()
        {
            HealIfLow(_playerOne);
            HealIfLow(_playerTwo);
            if (_playerOne.Stats != null && _lastPlayerHp < _playerOne.Stats.Hp)
            {
                _lastPlayerHp = _playerOne.Stats.Hp;
            }
        }

        private static void HealIfLow(PlayerController character)
        {
            if (character == null || character.Stats == null) return;
            int minSafeHp = Mathf.Max(20, Mathf.RoundToInt(character.Stats.MaxHp * 0.6f));
            if (character.Stats.Hp < minSafeHp)
            {
                character.Stats.Heal(character.Stats.MaxHp - character.Stats.Hp);
            }
        }

        private void MarkStepGoalCompleted()
        {
            if (_goalCompleted) return;
            _goalCompleted = true;
            _phase = StepPhase.CompletedPause;
            SyncTimeScaleWithPhase();
            if (_stepIndex < TotalSteps - 1)
            {
                _autoAdvanceTimer = AutoAdvanceDelay;
            }
            PublishStepUpdate();
        }

        private void PublishStepUpdate()
        {
            WorldMessenger.Publisher.Scope<TutorialScope>()
                .Publish(BuildStepMessage(), logger: WorldMessenger.QuietLogger);
        }

        private TutorialStepUpdatedMessage BuildStepMessage()
        {
            string leftKey = KeybindingManager.GetReadableKeyName(KeybindingManager.GetMoveLeft(0));
            string rightKey = KeybindingManager.GetReadableKeyName(KeybindingManager.GetMoveRight(0));
            string s1 = KeybindingManager.GetReadableKeyName(KeybindingManager.GetSkill(0, 0));
            string s5 = KeybindingManager.GetReadableKeyName(KeybindingManager.GetSkill(0, 4));

            bool spotlightFrozen = _phase == StepPhase.WaitingFrozen;

            return _stepIndex switch
            {
                0 => new TutorialStepUpdatedMessage(
                    stepIndex: 0,
                    totalSteps: TotalSteps,
                    title: "DI CHUYỂN & TỰ BẮN",
                    description:
                        $"Giữ nút Trái / Phải (hoặc {leftKey} / {rightKey}) để di chuyển.\n" +
                        "Đứng yên nhân vật sẽ tự bắn!",
                    actionHint: _goalCompleted
                        ? "Tốt lắm! Đang chuyển bước Kỹ năng..."
                        : spotlightFrozen
                            ? $"Nhấn giữ Di chuyển ({leftKey} / {rightKey}) để tiếp tục"
                            : "Giữ thêm một chút...",
                    nextButtonLabel: string.Empty,
                    highlightTarget: TutorialHighlightTarget.Move,
                    stepGoalCompleted: _goalCompleted,
                    spotlightDimActive: spotlightFrozen),

                1 => new TutorialStepUpdatedMessage(
                    stepIndex: 1,
                    totalSteps: TotalSteps,
                    title: "5 KỸ NĂNG (1–5)",
                    description:
                        $"Bấm 1 ô Skill góc phải (hoặc {s1}–{s5}) để tung chiêu.\n" +
                        "Mỗi chiêu có hồi chiêu riêng.",
                    actionHint: _goalCompleted
                        ? "Chuẩn! Đang sang bước Né tên..."
                        : spotlightFrozen
                            ? $"Bấm 1 ô Skill ({s1}–{s5}) để tung chiêu"
                            : "Đang tung chiêu...",
                    nextButtonLabel: string.Empty,
                    highlightTarget: TutorialHighlightTarget.Skills,
                    stepGoalCompleted: _goalCompleted,
                    spotlightDimActive: spotlightFrozen),

                2 => new TutorialStepUpdatedMessage(
                    stepIndex: 2,
                    totalSteps: TotalSteps,
                    title: "NÉ MŨI TÊN",
                    description:
                        "Khi tên địch lao tới gần, bấm Trái / Phải để né!\n" +
                        "Né xong đứng yên để bắn trả.",
                    actionHint: _goalCompleted
                        ? "Xuất sắc! Đang sang bước cuối..."
                        : spotlightFrozen
                            ? $"Nhấn Trái / Phải ({leftKey} / {rightKey}) ngay để né!"
                            : "Chú ý mũi tên bay tới...",
                    nextButtonLabel: string.Empty,
                    highlightTarget: TutorialHighlightTarget.Dodge,
                    stepGoalCompleted: _goalCompleted,
                    spotlightDimActive: spotlightFrozen),

                _ => new TutorialStepUpdatedMessage(
                    stepIndex: 3,
                    totalSteps: TotalSteps,
                    title: "MÁU, ĐỒNG HỒ & CÀI ĐẶT",
                    description:
                        "• Thanh Máu 2 bên: Hết trước là thua.\n" +
                        "• Đồng hồ 90s & nút ||: Hết giờ xét máu, bấm || để cài đặt.",
                    actionHint: "Hoàn tất hướng dẫn! Bấm để vào trận thật.",
                    nextButtonLabel: "VÀO TRẬN PVE",
                    highlightTarget: TutorialHighlightTarget.HudHealthTimer,
                    stepGoalCompleted: true,
                    spotlightDimActive: true)
            };
        }

        private void HandleAdvanceRequested()
        {
            if (_stepIndex < TotalSteps - 1)
            {
                EnterStep(_stepIndex + 1);
                return;
            }

            FinishTutorialAndPlayPve();
        }

        private void HandleSkipRequested()
        {
            ExitTutorialToMenu();
        }

        private void FinishTutorialAndPlayPve()
        {
            FinishTutorialInSingleSceneAsync(reloadMatch: true).Forget();
        }

        private void ExitTutorialToMenu()
        {
            FinishTutorialInSingleSceneAsync(reloadMatch: false).Forget();
        }

        private static async UniTaskVoid FinishTutorialInSingleSceneAsync(bool reloadMatch)
        {
            Time.timeScale = 1f;
            GameModeManager.CurrentMode = GameMode.PVE;
            if (UIManager.HasInstance)
            {
                await UIManager.Instance.HideAllActivitiesAsync(false);
            }
            StageController stage = StageController.HasInstance
                ? StageController.Instance
                : StageController.EnsureRuntimeInstance(bootStartScreen: false);
            if (reloadMatch) stage.ReloadCurrentArena();
            else stage.ReturnToMenu();
        }
    }
}
