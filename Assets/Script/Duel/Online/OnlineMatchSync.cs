using UnityEngine;

namespace AOG.Duel
{
    /// <summary>
    /// Đồng bộ trận PVP Online giữa 2 máy.
    ///
    /// Mô hình: MỖI MÁY TỰ CHẠY CẢ TRẬN. Trên máy nào thì mình cũng là PlayerOne (bên trái, điều khiển bằng nút như PVE),
    /// đối thủ là PlayerTwo (bên phải) bị điều khiển bởi NetworkInput. Thế giới được "soi gương" khi truyền vị trí.
    ///  - Mỗi máy gửi lệnh của mình (hướng đi, chiêu vừa bấm) để máy kia cho nhân vật đối thủ làm lại đúng động tác.
    ///  - Mỗi máy là người QUYẾT ĐỊNH máu và vị trí của nhân vật mình, gửi định kỳ để máy kia hiệu chỉnh.
    ///  - Cái chết và kết quả hết giờ được báo bằng sự kiện riêng, nên hai bên luôn thống nhất ai thắng.
    /// </summary>
    public sealed class OnlineMatchSync : MonoBehaviour
    {
        private const float StateSendInterval = 1f / 15f;
        private const float SnapDistance = 2.5f;
        private const float CorrectionStrength = 0.2f;

        private GameManager game;
        private PlayerController local;
        private PlayerController remote;
        private NetworkInput remoteInput;
        private Rigidbody2D remoteBody;
        private OnlineMatchService service;

        private float lastSentMove = float.NaN;
        private float nextStateTime;
        private Vector2 remoteTarget;
        private bool hasRemoteTarget;
        private float remoteMove; // đã soi gương

        public void Initialize(GameManager manager, PlayerController localPlayer, PlayerController remotePlayer,
            NetworkInput input, OnlineMatchService netService)
        {
            Detach();

            game = manager;
            local = localPlayer;
            remote = remotePlayer;
            remoteInput = input;
            remoteBody = remote != null ? remote.GetComponent<Rigidbody2D>() : null;
            service = netService;
            hasRemoteTarget = false;
            lastSentMove = float.NaN;
            nextStateTime = 0f;

            if (local != null) local.CommandRead += HandleLocalCommand;

            if (service != null)
            {
                service.InputReceived += HandleInputReceived;
                service.StateReceived += HandleStateReceived;
                service.DiedReceived += HandleDiedReceived;
                service.TimeUpReceived += HandleTimeUpReceived;
                service.OpponentLeft += HandleOpponentLeft;
                service.ConnectionLost += HandleConnectionLost;

                if (service.OpponentGone) HandleOpponentLeft();
            }
        }

        private void OnDestroy() => Detach();

        private void Detach()
        {
            if (local != null) local.CommandRead -= HandleLocalCommand;

            if (service != null)
            {
                service.InputReceived -= HandleInputReceived;
                service.StateReceived -= HandleStateReceived;
                service.DiedReceived -= HandleDiedReceived;
                service.TimeUpReceived -= HandleTimeUpReceived;
                service.OpponentLeft -= HandleOpponentLeft;
                service.ConnectionLost -= HandleConnectionLost;
            }
        }

        // ================== Gửi ==================

        private void HandleLocalCommand(InputCmd cmd)
        {
            if (service == null) return;

            int slot = -1;
            cmd.TryGetSkillSlot(out slot);

            bool moveChanged = float.IsNaN(lastSentMove) || !Mathf.Approximately(cmd.Move, lastSentMove);
            if (!moveChanged && slot < 0) return;

            lastSentMove = cmd.Move;
            service.SendInput(cmd.Move, slot);
        }

        private void Update()
        {
            if (service == null || local == null || Time.unscaledTime < nextStateTime) return;
            nextStateTime = Time.unscaledTime + StateSendInterval;

            Vector2 p = local.transform.position;
            float move = float.IsNaN(lastSentMove) ? 0f : lastSentMove;
            service.SendState(p.x, p.y, local.Stats.Hp, move);
        }

        // ================== Nhận ==================

        private void HandleInputReceived(float move, int skillSlot)
        {
            if (remoteInput == null) return;
            remoteMove = -move; // soi gương: đối thủ đi sang phải của họ = đi sang trái của mình
            remoteInput.SetMove(remoteMove);
            if (skillSlot >= 0) remoteInput.PressSkill(skillSlot);
        }

        private void HandleStateReceived(float x, float y, int hp, float move)
        {
            remoteTarget = new Vector2(-x, y); // soi gương theo trục x
            hasRemoteTarget = true;
            remoteMove = -move;
            if (remoteInput != null) remoteInput.SetMove(remoteMove);
            if (remote != null) remote.Stats.ApplyRemoteHp(hp);
        }

        private void HandleDiedReceived()
        {
            if (remote != null && remote.Stats.Alive && game != null && game.State == GameState.Playing)
            {
                remote.Die();
            }
        }

        private void HandleTimeUpReceived(int result)
        {
            if (game == null) return;

            // result tính từ góc nhìn chủ phòng: 1 = chủ phòng thắng, 2 = khách thắng, 0 = hòa
            bool iAmHost = service != null && service.IsHost;
            PlayerController winner = null;
            if (result == 1) winner = iAmHost ? local : remote;
            else if (result == 2) winner = iAmHost ? remote : local;
            game.FinishOnlineByTimeUp(winner);
        }

        private void HandleOpponentLeft()
        {
            if (game != null) game.HandleOnlineOpponentLeft();
        }

        private void HandleConnectionLost()
        {
            if (game != null) game.HandleOnlineConnectionLost();
        }

        // ================== Hiệu chỉnh vị trí đối thủ ==================

        private void FixedUpdate()
        {
            if (!hasRemoteTarget || remote == null || remoteBody == null || !remote.Alive) return;

            // Giữa 2 gói vị trí, đoán tiếp theo hướng đối thủ đang đi để chuyển động không bị giật.
            remoteTarget.x += remoteMove * remote.Stats.MoveSpeed * Time.fixedDeltaTime;

            Vector2 current = remoteBody.position;
            Vector2 diff = remoteTarget - current;
            if (diff.sqrMagnitude > SnapDistance * SnapDistance)
            {
                remoteBody.position = remoteTarget;
                return;
            }

            float dy = Mathf.Abs(diff.y) > 0.3f ? diff.y * CorrectionStrength : 0f;
            remoteBody.position = current + new Vector2(diff.x * CorrectionStrength, dy);
        }
    }
}
