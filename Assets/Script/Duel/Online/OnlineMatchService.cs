using System;
using System.Collections;
using AOG.Core.FirebaseService;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace AOG.Duel
{
    public enum OnlinePhase
    {
        Idle,
        Connecting,
        CreatingRoom,
        JoiningRoom,
        WaitingOpponent,
        Exchanging,
        Starting,
        InMatch
    }

    /// <summary>Hồ sơ trang bị của một người chơi, gửi cho đối thủ trước khi vào trận.</summary>
    public sealed class OnlineLoadout
    {
        public string Name = "Player";
        public int SkinIndex;
        public string BowId = string.Empty;
        public string[] SkillIds = new string[5];
    }

    /// <summary>
    /// Kết nối PVP Online qua Photon (PUN2): tạo/vào phòng bằng mã, trao đổi trang bị, bắt tay vào trận
    /// và chuyển các gói tin trong trận (lệnh điều khiển, vị trí/máu, chết, hết giờ).
    /// Phòng tối đa 2 người; người tạo phòng là "chủ phòng" (quyết định bản đồ và kết quả khi hết giờ).
    /// </summary>
    public sealed class OnlineMatchService : MonoBehaviourPunCallbacks, IOnEventCallback
    {
        // Vùng máy chủ cố định để 2 người luôn vào cùng một vùng (nếu để tự chọn, mỗi người có thể rơi vào vùng khác nhau).
        private const string FixedRegion = "asia";
        private const string GameVersion = "1";
        private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        private const int CodeLength = 5;
        private const float ReadyTimeoutSeconds = 25f;

        private const byte EvLoadout = 1;
        private const byte EvStart = 2;
        private const byte EvArenaReady = 3;
        private const byte EvInput = 4;
        private const byte EvState = 5;
        private const byte EvDied = 6;
        private const byte EvTimeUp = 7;

        private static OnlineMatchService _instance;
        public static OnlineMatchService Instance => _instance;
        public static bool HasInstance => _instance != null;

        public static OnlineMatchService GetOrCreate()
        {
            if (_instance != null) return _instance;
            GameObject go = new GameObject("OnlineMatchService");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<OnlineMatchService>();
            return _instance;
        }

        public OnlinePhase Phase { get; private set; } = OnlinePhase.Idle;
        public string Status { get; private set; } = string.Empty;
        public string RoomCode { get; private set; } = string.Empty;
        public OnlineLoadout Opponent { get; private set; }
        public bool IsHost => _iAmHost;
        public bool OpponentGone { get; private set; }
        public bool InRoom => PhotonNetwork.InRoom;

        /// <summary>Lỗi/ trạng thái cho giao diện đọc (chạy trên luồng chính).</summary>
        public event Action Changed;
        public event Action OpponentLeft;
        public event Action ConnectionLost;
        public event Action<float, int> InputReceived;               // move, skillSlot (-1 = không bấm chiêu)
        public event Action<float, float, int, float> StateReceived; // x, y, hp, move
        public event Action DiedReceived;
        public event Action<int> TimeUpReceived;                     // 0 = hòa, 1 = chủ phòng thắng, 2 = khách thắng

        private bool _iAmHost;
        private bool _wantCreate;
        private string _joinCode = string.Empty;
        private string _createdCode = string.Empty;
        private int _createRetries;
        private bool _sentLoadout;
        private bool _startSent;
        private bool _localReady;
        private bool _remoteReady;
        private Action _beginCallback;
        private Coroutine _readyTimeoutRoutine;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        // ================== Giao diện gọi ==================

        public bool IsBusy => Phase != OnlinePhase.Idle;

        public void CreateRoom()
        {
            if (IsBusy) return;
            ResetSession();
            _wantCreate = true;
            _iAmHost = true;
            _createRetries = 0;
            BeginConnect();
        }

        public void JoinRoom(string code)
        {
            if (IsBusy) return;
            code = (code ?? string.Empty).Trim().ToUpperInvariant();
            if (code.Length < 4)
            {
                SetStatus("Mã phòng chưa hợp lệ.");
                return;
            }

            ResetSession();
            _wantCreate = false;
            _iAmHost = false;
            _joinCode = code;
            BeginConnect();
        }

        /// <summary>Rời phòng, ngắt Photon và đưa mọi thứ về trạng thái rảnh (dùng khi về Menu hoặc hủy phòng).</summary>
        public void LeaveRoomAndReset()
        {
            bool wasOnline = Phase != OnlinePhase.Idle;
            ResetSession();
            Phase = OnlinePhase.Idle;
            Status = string.Empty;
            if (PhotonNetwork.IsConnected)
            {
                PhotonNetwork.Disconnect();
            }
            if (wasOnline) Changed?.Invoke();
        }

        // ================== Kết nối ==================

        private void BeginConnect()
        {
            if (!HasAppId())
            {
                Fail("Chưa cấu hình Photon App ID (Window ▸ Photon Unity Networking ▸ PUN Wizard).");
                return;
            }

            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                Fail("Không có kết nối mạng.");
                return;
            }

            Phase = OnlinePhase.Connecting;
            SetStatus("Đang kết nối máy chủ...");

            PhotonNetwork.AutomaticallySyncScene = false;
            PhotonNetwork.GameVersion = GameVersion;
            PhotonNetwork.NickName = BuildLocalLoadout().Name;

            if (PhotonNetwork.IsConnected)
            {
                if (PhotonNetwork.NetworkClientState == ClientState.ConnectedToMasterServer)
                {
                    ProceedAfterConnected();
                }
                // Còn lại: đang trong quá trình kết nối, chờ OnConnectedToMaster.
                return;
            }

            var settings = new AppSettings();
            PhotonNetwork.PhotonServerSettings.AppSettings.CopyTo(settings);
            settings.FixedRegion = FixedRegion;
            if (!PhotonNetwork.ConnectUsingSettings(settings, false))
            {
                Fail("Không thể bắt đầu kết nối.");
            }
        }

        private static bool HasAppId()
        {
            return PhotonNetwork.PhotonServerSettings != null &&
                   PhotonNetwork.PhotonServerSettings.AppSettings != null &&
                   !string.IsNullOrEmpty(PhotonNetwork.PhotonServerSettings.AppSettings.AppIdRealtime);
        }

        public override void OnConnectedToMaster()
        {
            if (Phase == OnlinePhase.Connecting)
            {
                ProceedAfterConnected();
            }
        }

        private void ProceedAfterConnected()
        {
            if (_wantCreate)
            {
                TryCreateRoom();
            }
            else
            {
                Phase = OnlinePhase.JoiningRoom;
                SetStatus($"Đang vào phòng {_joinCode}...");
                if (!PhotonNetwork.JoinRoom(_joinCode))
                {
                    Fail("Không thể vào phòng lúc này.");
                }
            }
        }

        private void TryCreateRoom()
        {
            Phase = OnlinePhase.CreatingRoom;
            SetStatus("Đang tạo phòng...");
            _createdCode = GenerateCode();
            var options = new RoomOptions { MaxPlayers = 2, IsVisible = false, IsOpen = true };
            if (!PhotonNetwork.CreateRoom(_createdCode, options, TypedLobby.Default))
            {
                Fail("Không thể tạo phòng lúc này.");
            }
        }

        public override void OnCreateRoomFailed(short returnCode, string message)
        {
            if (returnCode == ErrorCode.GameIdAlreadyExists && _createRetries < 3)
            {
                _createRetries++;
                TryCreateRoom();
                return;
            }
            Fail($"Tạo phòng thất bại: {message}");
        }

        public override void OnJoinRoomFailed(short returnCode, string message)
        {
            string text;
            if (returnCode == ErrorCode.GameDoesNotExist) text = "Không tìm thấy phòng với mã này.";
            else if (returnCode == ErrorCode.GameFull) text = "Phòng đã đầy.";
            else if (returnCode == ErrorCode.GameClosed) text = "Phòng đã đóng.";
            else text = $"Vào phòng thất bại: {message}";
            Fail(text);
        }

        public override void OnJoinedRoom()
        {
            RoomCode = PhotonNetwork.CurrentRoom != null ? PhotonNetwork.CurrentRoom.Name : _createdCode;
            _sentLoadout = false;
            _startSent = false;

            if (_iAmHost)
            {
                Phase = OnlinePhase.WaitingOpponent;
                SetStatus("Đang chờ đối thủ vào phòng...");
            }
            else
            {
                Phase = OnlinePhase.Exchanging;
                SetStatus("Đã vào phòng, đang chuẩn bị trận...");
                SendLoadout();
            }
        }

        public override void OnPlayerEnteredRoom(Player newPlayer)
        {
            if (!_iAmHost || Phase != OnlinePhase.WaitingOpponent) return;

            Phase = OnlinePhase.Exchanging;
            SetStatus("Đối thủ đã vào! Đang chuẩn bị trận...");
            if (PhotonNetwork.CurrentRoom != null) PhotonNetwork.CurrentRoom.IsOpen = false;
            SendLoadout();
        }

        public override void OnPlayerLeftRoom(Player otherPlayer)
        {
            if (Phase == OnlinePhase.Starting || Phase == OnlinePhase.InMatch)
            {
                OpponentGone = true;
                OpponentLeft?.Invoke();
                return;
            }

            if (_iAmHost)
            {
                Opponent = null;
                _sentLoadout = false;
                _startSent = false;
                if (PhotonNetwork.CurrentRoom != null) PhotonNetwork.CurrentRoom.IsOpen = true;
                Phase = OnlinePhase.WaitingOpponent;
                SetStatus("Đối thủ đã thoát. Đang chờ người khác...");
            }
            else
            {
                Fail("Chủ phòng đã thoát.");
            }
        }

        public override void OnDisconnected(DisconnectCause cause)
        {
            if (Phase == OnlinePhase.Idle) return; // do chính mình chủ động ngắt

            if (Phase == OnlinePhase.Starting || Phase == OnlinePhase.InMatch)
            {
                Phase = OnlinePhase.Idle;
                ConnectionLost?.Invoke();
                Changed?.Invoke();
                return;
            }

            Fail($"Mất kết nối máy chủ ({cause}).");
        }

        private void Fail(string message)
        {
            Debug.LogWarning($"[OnlineMatch] {message}");
            bool connected = PhotonNetwork.IsConnected;
            ResetSession();
            Phase = OnlinePhase.Idle;
            Status = message;
            if (connected) PhotonNetwork.Disconnect();
            Changed?.Invoke();
        }

        private void SetStatus(string message)
        {
            Status = message;
            Changed?.Invoke();
        }

        private void ResetSession()
        {
            if (_readyTimeoutRoutine != null)
            {
                StopCoroutine(_readyTimeoutRoutine);
                _readyTimeoutRoutine = null;
            }

            Opponent = null;
            RoomCode = string.Empty;
            OpponentGone = false;
            _sentLoadout = false;
            _startSent = false;
            _localReady = false;
            _remoteReady = false;
            _beginCallback = null;
            _wantCreate = false;
            _iAmHost = false;
            _joinCode = string.Empty;
        }

        private static string GenerateCode()
        {
            var chars = new char[CodeLength];
            for (int i = 0; i < CodeLength; i++)
            {
                chars[i] = CodeAlphabet[UnityEngine.Random.Range(0, CodeAlphabet.Length)];
            }
            return new string(chars);
        }

        // ================== Bắt tay vào trận ==================

        private void SendLoadout()
        {
            if (_sentLoadout) return;
            _sentLoadout = true;

            OnlineLoadout mine = BuildLocalLoadout();
            Raise(EvLoadout, new object[] { mine.Name, mine.SkinIndex, mine.BowId, mine.SkillIds }, true);
        }

        private void StartMatchAsHost()
        {
            if (_startSent) return;
            _startSent = true;

            int mapIndex = UnityEngine.Random.value < 0.5f ? 1 : 2;
            _localReady = false;
            _remoteReady = false;
            _beginCallback = null;

            Raise(EvStart, new object[] { mapIndex }, true);
            BeginLocalMatch(mapIndex);
        }

        private void BeginLocalMatch(int mapIndex)
        {
            Phase = OnlinePhase.Starting;
            SetStatus("Vào trận!");
            GameModeManager.CurrentMode = GameMode.Online;

            StageController stage = StageController.HasInstance
                ? StageController.Instance
                : StageController.EnsureRuntimeInstance(bootStartScreen: false);
            stage.EnterMatch(mapIndex == 2 ? "Map2" : "Map1");
        }

        /// <summary>
        /// GameManager gọi khi đã dựng xong đấu trường trên máy này. Khi CẢ HAI máy đều xong thì callback chạy (bắt đầu đếm ngược).
        /// </summary>
        public void ReportArenaReady(Action beginCountdown)
        {
            _beginCallback = beginCountdown;
            _localReady = true;
            Raise(EvArenaReady, null, true);

            if (_readyTimeoutRoutine != null) StopCoroutine(_readyTimeoutRoutine);
            _readyTimeoutRoutine = StartCoroutine(ReadyTimeout());
            TryBegin();
        }

        private IEnumerator ReadyTimeout()
        {
            yield return new WaitForSecondsRealtime(ReadyTimeoutSeconds);
            _readyTimeoutRoutine = null;
            if (_beginCallback != null)
            {
                _beginCallback = null;
                ConnectionLost?.Invoke();
            }
        }

        private void TryBegin()
        {
            if (!_localReady || !_remoteReady || _beginCallback == null) return;

            Action callback = _beginCallback;
            _beginCallback = null;
            if (_readyTimeoutRoutine != null)
            {
                StopCoroutine(_readyTimeoutRoutine);
                _readyTimeoutRoutine = null;
            }
            Phase = OnlinePhase.InMatch;
            callback.Invoke();
        }

        // ================== Gói tin trong trận ==================

        public void SendInput(float move, int skillSlot)
        {
            Raise(EvInput, new object[] { move, skillSlot }, true);
        }

        public void SendState(float x, float y, int hp, float move)
        {
            Raise(EvState, new object[] { x, y, hp, move }, false);
        }

        public void SendDied() => Raise(EvDied, null, true);
        public void SendTimeUp(int result) => Raise(EvTimeUp, result, true);

        private static void Raise(byte code, object content, bool reliable)
        {
            if (!PhotonNetwork.InRoom) return;
            var options = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
            PhotonNetwork.RaiseEvent(code, content, options, reliable ? SendOptions.SendReliable : SendOptions.SendUnreliable);
        }

        public void OnEvent(EventData photonEvent)
        {
            try
            {
                switch (photonEvent.Code)
                {
                    case EvLoadout:
                        HandleLoadout(photonEvent.CustomData as object[]);
                        break;

                    case EvStart:
                        if (!_iAmHost && photonEvent.CustomData is object[] startData && startData.Length > 0)
                        {
                            _localReady = false;
                            _remoteReady = false;
                            _beginCallback = null;
                            BeginLocalMatch(Convert.ToInt32(startData[0]));
                        }
                        break;

                    case EvArenaReady:
                        _remoteReady = true;
                        TryBegin();
                        break;

                    case EvInput:
                        if (photonEvent.CustomData is object[] input && input.Length >= 2)
                        {
                            InputReceived?.Invoke(Convert.ToSingle(input[0]), Convert.ToInt32(input[1]));
                        }
                        break;

                    case EvState:
                        if (photonEvent.CustomData is object[] state && state.Length >= 4)
                        {
                            StateReceived?.Invoke(Convert.ToSingle(state[0]), Convert.ToSingle(state[1]),
                                Convert.ToInt32(state[2]), Convert.ToSingle(state[3]));
                        }
                        break;

                    case EvDied:
                        DiedReceived?.Invoke();
                        break;

                    case EvTimeUp:
                        TimeUpReceived?.Invoke(Convert.ToInt32(photonEvent.CustomData));
                        break;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[OnlineMatch] Lỗi xử lý gói tin {photonEvent.Code}: {ex}");
            }
        }

        private void HandleLoadout(object[] data)
        {
            if (data == null || data.Length < 4) return;

            Opponent = new OnlineLoadout
            {
                Name = Convert.ToString(data[0]),
                SkinIndex = Convert.ToInt32(data[1]),
                BowId = Convert.ToString(data[2]),
                SkillIds = data[3] as string[] ?? new string[5]
            };

            if (_iAmHost && (Phase == OnlinePhase.Exchanging || Phase == OnlinePhase.WaitingOpponent))
            {
                Phase = OnlinePhase.Exchanging;
                SendLoadout(); // đảm bảo khách nhận được trang bị của chủ phòng trước gói bắt đầu
                StartMatchAsHost();
            }
        }

        // ================== Trang bị của mình ==================

        public static OnlineLoadout BuildLocalLoadout()
        {
            var loadout = new OnlineLoadout();

            if (FirebaseGameService.HasInstance)
            {
                loadout.Name = FirebaseGameService.Instance.PlayerName;
            }

            if (CharacterSkinManager.HasInstance)
            {
                loadout.SkinIndex = CharacterSkinManager.Instance.CurrentSkinIndex;
            }

            PlayerLoadoutManager manager = PlayerLoadoutManager.Instance;
            if (manager != null)
            {
                BowData bow = manager.GetBowForSet(manager.ActiveSkillSet);
                if (bow != null)
                {
                    loadout.BowId = !string.IsNullOrEmpty(bow.BowId) ? bow.BowId : bow.name;
                }

                SkillData[] skills = manager.EquippedSkills;
                for (int i = 0; i < 5; i++)
                {
                    SkillData skill = skills != null && i < skills.Length ? skills[i] : null;
                    loadout.SkillIds[i] = skill != null
                        ? (!string.IsNullOrEmpty(skill.SkillId) ? skill.SkillId : skill.name)
                        : string.Empty;
                }
            }

            return loadout;
        }
    }
}
