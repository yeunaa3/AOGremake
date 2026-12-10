using System;
using System.Collections.Generic;
using AOG.Core.PubSub;
using AOG.Duel;
using Firebase.Auth;
using Firebase.Crashlytics;
using Firebase.Extensions;
using Firebase.Firestore;
using Firebase.RemoteConfig;
using UnityEngine;
using ZBase.Foundation.PubSub;

namespace AOG.Core.FirebaseService
{
    /// <summary>
    /// Dich vu tich hop Firebase truc tiep vao game:
    /// 1. Tu dong dang nhap khach (Auth Anonymous) de co UID duy nhat.
    /// 2. Tu dong tai Remote Config (match_duration, welcome_banner) ap dung vao tran dau.
    /// 3. Luu / tai ho so nguoi choi thu cong (UID, ten, 4 set cung & ky nang, skin, thong so tran) voi Firestore.
    /// 4. Tu dong gan ngu canh (UID, game mode, cung dang cam) vao Crashlytics.
    /// </summary>
    public sealed class FirebaseGameService : MonoBehaviour
    {
        public static FirebaseGameService Instance { get; private set; }
        public static bool HasInstance => Instance != null && !_isQuitting;
        public static event Action OnCloudDataUpdated;

        private static bool _isQuitting;

        [Header("Thong so doc tu Remote Config")]
        [SerializeField] private bool hasFetchedRemoteConfig;
        [SerializeField] private float remoteMatchDuration = 90f;
        [SerializeField] private string remoteWelcomeBanner = "Chao mung den voi AOG!";

        [Header("Thong so ho so Firestore (players/{uid})")]
        [SerializeField] private string currentUid = string.Empty;
        [SerializeField] private string playerName = "Archer_01";
        [SerializeField] private bool isGoogleLinked;
        [SerializeField] private string googleEmail = string.Empty;
        [SerializeField] private int cloudWins;
        [SerializeField] private int cloudLosses;
        [SerializeField] private int cloudMatchesPlayed;
        [SerializeField] private int playTimeSeconds;
        [SerializeField] private int bestWinStreak;
        [SerializeField] private int currentWinStreak;

        private const string PrefKeyPlayerName = "AOG_PlayerName";
        private const string PrefKeyLocalWins = "AOG_LocalWins";
        private const string PrefKeyLocalLosses = "AOG_LocalLosses";
        private const string PrefKeyLocalMatches = "AOG_LocalMatches";
        private const string PrefKeyLocalPlayTime = "AOG_LocalPlayTimeSeconds";
        private const string PrefKeyLocalBestStreak = "AOG_LocalBestWinStreak";
        private const string PrefKeyLocalCurrentStreak = "AOG_LocalCurrentWinStreak";

        private readonly List<ISubscription> _subs = new();
        private bool _startedSync;
        private bool _remoteDefaultsSet;
        private bool _isFetchingRemoteConfig;
        private bool _isSavingCloud;
        private bool _isLoadingCloud;
        private bool _isAuthBusy;
        private bool _firestoreWarmed;
        private bool _isTrackingFightTime;
        private float _matchFightStartRealtime;
        private float _lastRemoteFetchTime = -999f;

        public bool HasFetchedRemoteConfig => hasFetchedRemoteConfig;
        public float RemoteMatchDuration => remoteMatchDuration;
        public string RemoteWelcomeBanner => remoteWelcomeBanner;
        public string CurrentUid => currentUid;
        public bool HasSignedIn => !string.IsNullOrEmpty(currentUid);
        public bool IsGoogleLinked => isGoogleLinked;
        public string GoogleEmail => googleEmail;
        public string PlayerName => string.IsNullOrWhiteSpace(playerName) ? "Archer_01" : playerName;
        public int CloudWins => cloudWins;
        public int CloudLosses => cloudLosses;
        public int CloudMatchesPlayed => cloudMatchesPlayed;
        public int PlayTimeSeconds => playTimeSeconds;
        public int BestWinStreak => bestWinStreak;
        public int CurrentWinStreak => currentWinStreak;
        public int WinRatePercent => cloudMatchesPlayed > 0
            ? Mathf.RoundToInt(cloudWins * 100f / cloudMatchesPlayed)
            : 0;

        private void Awake()
        {
            _isQuitting = false;
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            LoadLocalStats();
        }

        private void LoadLocalStats()
        {
            playerName = PlayerPrefs.GetString(PrefKeyPlayerName, playerName);
            if (string.IsNullOrWhiteSpace(playerName)) playerName = "Archer_01";
            cloudWins = PlayerPrefs.GetInt(PrefKeyLocalWins, cloudWins);
            cloudLosses = PlayerPrefs.GetInt(PrefKeyLocalLosses, cloudLosses);
            cloudMatchesPlayed = PlayerPrefs.GetInt(PrefKeyLocalMatches, cloudMatchesPlayed);
            playTimeSeconds = PlayerPrefs.GetInt(PrefKeyLocalPlayTime, playTimeSeconds);
            bestWinStreak = PlayerPrefs.GetInt(PrefKeyLocalBestStreak, bestWinStreak);
            currentWinStreak = PlayerPrefs.GetInt(PrefKeyLocalCurrentStreak, currentWinStreak);
        }

        private void SaveLocalStats()
        {
            PlayerPrefs.SetString(PrefKeyPlayerName, PlayerName);
            PlayerPrefs.SetInt(PrefKeyLocalWins, cloudWins);
            PlayerPrefs.SetInt(PrefKeyLocalLosses, cloudLosses);
            PlayerPrefs.SetInt(PrefKeyLocalMatches, cloudMatchesPlayed);
            PlayerPrefs.SetInt(PrefKeyLocalPlayTime, playTimeSeconds);
            PlayerPrefs.SetInt(PrefKeyLocalBestStreak, bestWinStreak);
            PlayerPrefs.SetInt(PrefKeyLocalCurrentStreak, currentWinStreak);
            PlayerPrefs.Save();
        }

        public void SetPlayerName(string newName)
        {
            string cleaned = string.IsNullOrWhiteSpace(newName) ? "Archer_01" : newName.Trim();
            if (cleaned.Length > 16) cleaned = cleaned.Substring(0, 16);

            playerName = cleaned;
            PlayerPrefs.SetString(PrefKeyPlayerName, playerName);
            PlayerPrefs.Save();

            if (FirebaseBoot.IsReady)
            {
                Crashlytics.SetCustomKey("player_name", playerName);
            }

            OnCloudDataUpdated?.Invoke();
        }

        private void OnEnable()
        {
            FirebaseBoot.OnFirebaseReady -= HandleFirebaseReady;
            FirebaseBoot.OnFirebaseReady += HandleFirebaseReady;

            SubscribeGameplayEvents();

            if (FirebaseBoot.IsReady)
            {
                HandleFirebaseReady();
            }
        }

        private void OnDisable()
        {
            FirebaseBoot.OnFirebaseReady -= HandleFirebaseReady;
            ClearGameplayEvents();
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused && FirebaseBoot.IsReady)
            {
                RefreshRemoteConfig(3f);
            }
        }

        private void OnApplicationQuit() => _isQuitting = true;

        private void OnDestroy()
        {
            ClearGameplayEvents();
            if (Instance == this) Instance = null;
        }

        private void SubscribeGameplayEvents()
        {
            ClearGameplayEvents();
            _subs.Add(WorldMessenger.Subscriber.Scope<LoadoutScope>().Subscribe<BowChangedMessage>(HandleBowChanged));
            _subs.Add(WorldMessenger.Subscriber.Scope<GameplayScope>().Subscribe<MatchStateChangedMessage>(HandleMatchStateChanged));
            _subs.Add(WorldMessenger.Subscriber.Scope<GameplayScope>().Subscribe<MatchFinishedMessage>(HandleMatchFinished));
        }

        private void ClearGameplayEvents()
        {
            for (int i = 0; i < _subs.Count; i++)
            {
                _subs[i]?.Dispose();
            }
            _subs.Clear();
        }

        private void HandleFirebaseReady()
        {
            if (_startedSync || !FirebaseBoot.IsReady) return;
            _startedSync = true;

            AutoSignInOnly();
            AutoFetchRemoteConfig();
        }

        private void AutoSignInOnly()
        {
            FirebaseAuth auth = FirebaseAuth.DefaultInstance;
            if (auth.CurrentUser != null)
            {
                OnAuthenticated(auth.CurrentUser);
                return;
            }

            auth.SignInAnonymouslyAsync().ContinueWithOnMainThread(task =>
            {
                if (task.IsFaulted || task.IsCanceled || task.Result == null || task.Result.User == null)
                {
                    Debug.LogWarning($"[FirebaseGameService] Tu dong dang nhap Anonymous that bai: {task.Exception}");
                    return;
                }

                OnAuthenticated(task.Result.User);
            });
        }

        private void OnAuthenticated(FirebaseUser user)
        {
            if (user == null) return;
            RefreshAuthUserState(user);
            Debug.Log($"[FirebaseGameService] Auth san sang: UID={currentUid}, Google={isGoogleLinked} ({googleEmail})");
            OnCloudDataUpdated?.Invoke();
        }

        private void RefreshAuthUserState(FirebaseUser user)
        {
            if (user == null) return;

            currentUid = user.UserId;
            string email = user.Email;
            string gName = user.DisplayName;
            bool googleProviderFound = false;

            if (user.ProviderData != null)
            {
                foreach (IUserInfo info in user.ProviderData)
                {
                    if (info == null) continue;
                    if (string.Equals(info.ProviderId, "google.com", StringComparison.OrdinalIgnoreCase))
                    {
                        googleProviderFound = true;
                        if (string.IsNullOrEmpty(email) && !string.IsNullOrEmpty(info.Email))
                        {
                            email = info.Email;
                        }
                        if (string.IsNullOrEmpty(gName) && !string.IsNullOrEmpty(info.DisplayName))
                        {
                            gName = info.DisplayName;
                        }
                    }
                }
            }

            isGoogleLinked = googleProviderFound || !user.IsAnonymous;
            googleEmail = email ?? string.Empty;

            if (isGoogleLinked && (string.IsNullOrEmpty(playerName) || playerName == "Archer_01") && !string.IsNullOrWhiteSpace(gName))
            {
                playerName = gName.Trim().Length > 16 ? gName.Trim().Substring(0, 16) : gName.Trim();
                PlayerPrefs.SetString(PrefKeyPlayerName, playerName);
                PlayerPrefs.Save();
            }

            if (FirebaseBoot.IsReady)
            {
                Crashlytics.SetUserId(currentUid);
                Crashlytics.SetCustomKey("auth_provider", isGoogleLinked ? "google.com" : "anonymous");
                Crashlytics.SetCustomKey("player_name", PlayerName);
                Crashlytics.SetCustomKey("equipped_bow", GetEquippedBowName());
            }
        }

        public void ContinueWithGoogle(bool switchAccountIfLinked = false, Action<bool, string> onCompleted = null)
        {
            if (!FirebaseBoot.IsReady)
            {
                onCompleted?.Invoke(false, "Firebase chua san sang (kiem tra mang).");
                return;
            }
            if (_isAuthBusy || _isSavingCloud || _isLoadingCloud)
            {
                onCompleted?.Invoke(false, "Dang xu ly dang nhap...");
                return;
            }

#if UNITY_EDITOR
            onCompleted?.Invoke(false, "Continue with Google chay tren APK Android (bat Google Sign-In + SHA-1 tren Firebase Console).");
            return;
#else
            _isAuthBusy = true;
            var providerData = new FederatedOAuthProviderData
            {
                ProviderId = "google.com",
                Scopes = new[] { "profile", "email" },
                CustomParameters = new Dictionary<string, string>
                {
                    { "prompt", "select_account" }
                }
            };
            var provider = new FederatedOAuthProvider(providerData);

            FirebaseAuth auth = FirebaseAuth.DefaultInstance;
            FirebaseUser currentUser = auth.CurrentUser;

            if (!switchAccountIfLinked && currentUser != null && currentUser.IsAnonymous)
            {
                currentUser.LinkWithProviderAsync(provider).ContinueWithOnMainThread(linkTask =>
                {
                    if (!linkTask.IsFaulted && !linkTask.IsCanceled && linkTask.Result != null && linkTask.Result.User != null)
                    {
                        _isAuthBusy = false;
                        RefreshAuthUserState(linkTask.Result.User);
                        OnCloudDataUpdated?.Invoke();
                        string label = !string.IsNullOrEmpty(googleEmail) ? googleEmail : currentUid;
                        onCompleted?.Invoke(true, $"Da lien ket Google: {label}");
                        return;
                    }

                    if (IsCredentialCollision(linkTask.Exception))
                    {
                        // Gmail nay da tung choi truoc do -> dang nhap vao UID Google cu
                        SignInWithGoogleProvider(auth, provider, onCompleted);
                        return;
                    }

                    _isAuthBusy = false;
                    if (linkTask.IsCanceled || IsUserCancelledAuth(linkTask.Exception))
                    {
                        onCompleted?.Invoke(false, "Da huy dang nhap Google.");
                        return;
                    }

                    Debug.LogWarning($"[FirebaseGameService] LinkWithProvider Google that bai: {linkTask.Exception}");
                    onCompleted?.Invoke(false, $"Lien ket Google loi: {ExtractShortAuthError(linkTask.Exception)}");
                });
                return;
            }

            SignInWithGoogleProvider(auth, provider, onCompleted);
#endif
        }

#if !UNITY_EDITOR
        private void SignInWithGoogleProvider(FirebaseAuth auth, FederatedOAuthProvider provider, Action<bool, string> onCompleted)
        {
            auth.SignInWithProviderAsync(provider).ContinueWithOnMainThread(signInTask =>
            {
                _isAuthBusy = false;
                if (signInTask.IsFaulted || signInTask.IsCanceled || signInTask.Result == null || signInTask.Result.User == null)
                {
                    if (signInTask.IsCanceled || IsUserCancelledAuth(signInTask.Exception))
                    {
                        onCompleted?.Invoke(false, "Da huy dang nhap Google.");
                        return;
                    }

                    Debug.LogWarning($"[FirebaseGameService] SignInWithProvider Google that bai: {signInTask.Exception}");
                    onCompleted?.Invoke(false, $"Dang nhap Google loi: {ExtractShortAuthError(signInTask.Exception)}");
                    return;
                }

                RefreshAuthUserState(signInTask.Result.User);
                string accountLabel = !string.IsNullOrEmpty(googleEmail) ? googleEmail : currentUid;

                // Neu may moi chua co tran nao thi tu dong tai Cloud save cua Google nay ve
                if (cloudMatchesPlayed == 0 && cloudWins == 0 && cloudLosses == 0)
                {
                    LoadProfileFromCloud((loaded, _) =>
                    {
                        OnCloudDataUpdated?.Invoke();
                        onCompleted?.Invoke(true, loaded
                            ? $"Da dang nhap Google & tai Cloud: {accountLabel}"
                            : $"Da dang nhap Google: {accountLabel}");
                    });
                    return;
                }

                OnCloudDataUpdated?.Invoke();
                onCompleted?.Invoke(true, $"Da dang nhap Google: {accountLabel}");
            });
        }

        private static bool IsCredentialCollision(AggregateException ex)
        {
            if (ex == null) return false;
            foreach (Exception inner in ex.Flatten().InnerExceptions)
            {
                if (inner is global::Firebase.FirebaseException fbEx)
                {
                    int code = fbEx.ErrorCode;
                    if (code == (int)AuthError.CredentialAlreadyInUse ||
                        code == (int)AuthError.AccountExistsWithDifferentCredentials ||
                        code == (int)AuthError.EmailAlreadyInUse)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool IsUserCancelledAuth(AggregateException ex)
        {
            if (ex == null) return false;
            foreach (Exception inner in ex.Flatten().InnerExceptions)
            {
                if (inner is global::Firebase.FirebaseException fbEx)
                {
                    int code = fbEx.ErrorCode;
                    if (code == (int)AuthError.Cancelled || code == (int)AuthError.WebContextCancelled)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static string ExtractShortAuthError(AggregateException ex)
        {
            if (ex == null) return "Unknown error";
            foreach (Exception inner in ex.Flatten().InnerExceptions)
            {
                if (inner is global::Firebase.FirebaseException fbEx)
                {
                    return $"({fbEx.ErrorCode}) {fbEx.Message}";
                }
            }
            return ex.InnerException != null ? ex.InnerException.Message : ex.Message;
        }
#endif

        public void RefreshRemoteConfig(float minIntervalSeconds = 3f)
        {
            if (!FirebaseBoot.IsReady || _isFetchingRemoteConfig) return;
            if (hasFetchedRemoteConfig && Time.unscaledTime - _lastRemoteFetchTime < minIntervalSeconds) return;
            AutoFetchRemoteConfig();
        }

        private void AutoFetchRemoteConfig()
        {
            if (_isFetchingRemoteConfig) return;
            _isFetchingRemoteConfig = true;
            _lastRemoteFetchTime = Time.unscaledTime;

            FirebaseRemoteConfig rc = FirebaseRemoteConfig.DefaultInstance;
            rc.SetConfigSettingsAsync(new ConfigSettings { MinimumFetchIntervalInMilliseconds = 0 })
                .ContinueWithOnMainThread(_ =>
                {
                    if (_remoteDefaultsSet)
                    {
                        FetchAndActivateRemoteConfig(rc);
                        return;
                    }

                    var defaults = new Dictionary<string, object>
                    {
                        { "match_duration", 90L },
                        { "welcome_banner", "Chao mung den voi AOG!" }
                    };

                    rc.SetDefaultsAsync(defaults).ContinueWithOnMainThread(defTask =>
                    {
                        if (defTask.IsFaulted)
                        {
                            Debug.LogWarning($"[FirebaseGameService] SetDefaults Remote Config loi: {defTask.Exception}");
                        }
                        _remoteDefaultsSet = true;
                        FetchAndActivateRemoteConfig(rc);
                    });
                });
        }

        private void FetchAndActivateRemoteConfig(FirebaseRemoteConfig rc)
        {
            rc.FetchAsync(TimeSpan.Zero).ContinueWithOnMainThread(fetchTask =>
            {
                if (fetchTask.IsFaulted || fetchTask.IsCanceled)
                {
                    _isFetchingRemoteConfig = false;
                    Debug.LogWarning($"[FirebaseGameService] Fetch Remote Config that bai ({rc.Info.LastFetchStatus}): {fetchTask.Exception}");
                    return;
                }

                rc.ActivateAsync().ContinueWithOnMainThread(actTask =>
                {
                    _isFetchingRemoteConfig = false;
                    if (actTask.IsFaulted || actTask.IsCanceled)
                    {
                        Debug.LogWarning($"[FirebaseGameService] Activate Remote Config that bai: {actTask.Exception}");
                        return;
                    }

                    ConfigValue durationVal = rc.GetValue("match_duration");
                    ConfigValue bannerVal = rc.GetValue("welcome_banner");
                    long duration = durationVal.LongValue;
                    string banner = bannerVal.StringValue;

                    if (duration > 0) remoteMatchDuration = duration;
                    if (!string.IsNullOrEmpty(banner)) remoteWelcomeBanner = banner;
                    hasFetchedRemoteConfig = true;

                    Debug.Log($"[FirebaseGameService] Remote Config da kich hoat (Source={durationVal.Source}, Status={rc.Info.LastFetchStatus}): match_duration={remoteMatchDuration}s, welcome_banner=\"{remoteWelcomeBanner}\"");
                    OnCloudDataUpdated?.Invoke();
                });
            });
        }

        private void HandleBowChanged(BowChangedMessage msg)
        {
            string bowName = msg.Bow != null ? (!string.IsNullOrEmpty(msg.Bow.DisplayName) ? msg.Bow.DisplayName : msg.Bow.name) : "Default";
            if (FirebaseBoot.IsReady)
            {
                Crashlytics.SetCustomKey("equipped_bow", bowName);
                Crashlytics.Log($"Player doi cung sang: {bowName}");
            }
        }

        private void HandleMatchStateChanged(MatchStateChangedMessage msg)
        {
            if (msg.State == GameState.Playing && !GameModeManager.IsTutorial)
            {
                _matchFightStartRealtime = Time.realtimeSinceStartup;
                _isTrackingFightTime = true;
            }
            else if (msg.State == GameState.Waiting)
            {
                _isTrackingFightTime = false;
            }

            if (!FirebaseBoot.IsReady) return;
            Crashlytics.SetCustomKey("game_mode", GameModeManager.CurrentMode.ToString());
            Crashlytics.SetCustomKey("equipped_bow", GetEquippedBowName());
            Crashlytics.Log($"Match state -> {msg.State} (Mode={GameModeManager.CurrentMode})");
        }

        private void HandleMatchFinished(MatchFinishedMessage msg)
        {
            if (_isTrackingFightTime)
            {
                int elapsed = Mathf.RoundToInt(Mathf.Max(0f, Time.realtimeSinceStartup - _matchFightStartRealtime));
                playTimeSeconds += elapsed;
                _isTrackingFightTime = false;
            }

            if (GameModeManager.IsTutorial || msg.PlayerOne == null) return;

            cloudMatchesPlayed++;
            bool playerWon = msg.Winner == msg.PlayerOne;
            if (playerWon)
            {
                cloudWins++;
                currentWinStreak++;
                bestWinStreak = Mathf.Max(bestWinStreak, currentWinStreak);
            }
            else if (msg.Winner != null)
            {
                cloudLosses++;
                currentWinStreak = 0;
            }

            SaveLocalStats();

            if (FirebaseBoot.IsReady)
            {
                Crashlytics.Log($"MatchFinished: mode={GameModeManager.CurrentMode}, won={playerWon}, totalWins={cloudWins}, streak={currentWinStreak}");
            }
            OnCloudDataUpdated?.Invoke();
        }

        public void SaveProfileToCloud(Action<bool, string> onCompleted = null)
        {
            if (!FirebaseBoot.IsReady)
            {
                onCompleted?.Invoke(false, "Firebase chua san sang (kiem tra mang).");
                return;
            }
            if (_isSavingCloud || _isLoadingCloud)
            {
                onCompleted?.Invoke(false, "Dang dong bo du lieu Cloud...");
                return;
            }

            EnsureUidAndRun(uid =>
            {
                _isSavingCloud = true;
                WarmFirestoreThen(() => WriteProfileSnapshot(onCompleted));
            }, onCompleted);
        }

        /// <summary>
        /// Test thuc te tren Android: neu thao tac Firestore DAU TIEN trong phien la SetAsync (Luu Cloud) thi app bi van,
        /// nhung neu da co mot lan doc (Tai Cloud / dang nhap Google tu dong tai) thi Luu chay binh thuong.
        /// Nen truoc lan ghi dau tien, doc players/{uid} mot lan de khoi tao Firestore theo dung thu tu da chay duoc.
        /// Loi doc (mat mang, chua co ban luu...) bi bo qua vi chi can khoi tao xong la du.
        /// </summary>
        private void WarmFirestoreThen(Action next)
        {
            if (_firestoreWarmed)
            {
                next?.Invoke();
                return;
            }

            try
            {
                Crashlytics.Log("Firestore warm-up: doc players/{uid} truoc lan ghi dau tien");
                FirebaseFirestore.DefaultInstance
                    .Collection("players")
                    .Document(currentUid)
                    .GetSnapshotAsync()
                    .ContinueWithOnMainThread(_ =>
                    {
                        _firestoreWarmed = true;
                        next?.Invoke();
                    });
            }
            catch (Exception ex)
            {
                Debug.LogError($"[FirebaseGameService] Loi khoi tao Firestore: {ex}");
                Crashlytics.LogException(ex);
                _firestoreWarmed = true;
                next?.Invoke();
            }
        }

        public void LoadProfileFromCloud(Action<bool, string> onCompleted = null)
        {
            if (!FirebaseBoot.IsReady)
            {
                onCompleted?.Invoke(false, "Firebase chua san sang (kiem tra mang).");
                return;
            }
            if (_isSavingCloud || _isLoadingCloud)
            {
                onCompleted?.Invoke(false, "Dang dong bo du lieu Cloud...");
                return;
            }

            EnsureUidAndRun(uid =>
            {
                _isLoadingCloud = true;
                ReadProfileSnapshot(onCompleted);
            }, onCompleted);
        }

        private void EnsureUidAndRun(Action<string> onUidReady, Action<bool, string> onFailed)
        {
            if (!string.IsNullOrEmpty(currentUid))
            {
                onUidReady?.Invoke(currentUid);
                return;
            }

            FirebaseAuth.DefaultInstance.SignInAnonymouslyAsync().ContinueWithOnMainThread(authTask =>
            {
                if (authTask.IsFaulted || authTask.IsCanceled || authTask.Result == null || authTask.Result.User == null)
                {
                    onFailed?.Invoke(false, "Khong dang nhap duoc Firebase Auth.");
                    return;
                }

                currentUid = authTask.Result.User.UserId;
                Crashlytics.SetUserId(currentUid);
                Crashlytics.SetCustomKey("player_name", PlayerName);
                onUidReady?.Invoke(currentUid);
            });
        }

        private void WriteProfileSnapshot(Action<bool, string> onCompleted)
        {
            try
            {
                string bowName = GetEquippedBowName();
                int activeSet = 1;

                PlayerLoadoutManager loadout = PlayerLoadoutManager.Instance;
                string[] bowIds = new string[PlayerLoadoutManager.MaxSkillSets];
                string[][] skillIds = new string[PlayerLoadoutManager.MaxSkillSets][];
                if (loadout != null)
                {
                    loadout.ExportAllSetsSnapshot(out int activeIdx, out bowIds, out skillIds);
                    activeSet = activeIdx + 1;
                }

                int skinIndex = CharacterSkinManager.Instance != null
                    ? CharacterSkinManager.Instance.CurrentSkinIndex
                    : 0;

                // Dung map phang (chi string / long / ServerTimestamp) de tranh loi serialize List/Nested Map tren Android IL2CPP.
                var data = new Dictionary<string, object>
                {
                    { "uid", currentUid ?? string.Empty },
                    { "authProvider", isGoogleLinked ? "google.com" : "anonymous" },
                    { "googleEmail", googleEmail ?? string.Empty },
                    { "displayName", PlayerName },
                    { "equippedBow", bowName },
                    { "equippedSkinIndex", (long)skinIndex },
                    { "activeSkillSet", (long)activeSet },
                    { "wins", (long)cloudWins },
                    { "losses", (long)cloudLosses },
                    { "matchesPlayed", (long)cloudMatchesPlayed },
                    { "playTimeSeconds", (long)playTimeSeconds },
                    { "bestWinStreak", (long)bestWinStreak },
                    { "currentWinStreak", (long)currentWinStreak },
                    { "updatedAt", FieldValue.ServerTimestamp }
                };

                for (int s = 0; s < PlayerLoadoutManager.MaxSkillSets; s++)
                {
                    string setBowId = bowIds != null && s < bowIds.Length ? (bowIds[s] ?? string.Empty) : string.Empty;
                    string[] slotIds = skillIds != null && s < skillIds.Length ? skillIds[s] : null;
                    string joinedSkills = JoinSkillSlotIds(slotIds);

                    data[$"set{s + 1}Bow"] = setBowId;
                    data[$"set{s + 1}Skills"] = joinedSkills;
                }

                FirebaseFirestore.DefaultInstance
                    .Collection("players")
                    .Document(currentUid)
                    .SetAsync(data, SetOptions.MergeAll)
                    .ContinueWithOnMainThread(task =>
                    {
                        _isSavingCloud = false;
                        if (task.IsFaulted || task.IsCanceled)
                        {
                            Debug.LogWarning($"[FirebaseGameService] Khong luu duoc len Firestore: {task.Exception}");
                            onCompleted?.Invoke(false, "Luu that bai (kiem tra mang / Rules).");
                            return;
                        }

                        Debug.Log($"[FirebaseGameService] Da luu players/{currentUid} (4 sets, skin={skinIndex}, Bow={bowName}, Wins={cloudWins})");
                        OnCloudDataUpdated?.Invoke();
                        onCompleted?.Invoke(true, $"Da luu Cloud! (4 Set | Cung: {bowName})");
                    });
            }
            catch (Exception ex)
            {
                _isSavingCloud = false;
                Debug.LogError($"[FirebaseGameService] Loi chuan bi du lieu luu Cloud: {ex}");
                Crashlytics.LogException(ex);
                onCompleted?.Invoke(false, "Luu that bai (loi du lieu).");
            }
        }

        private static string JoinSkillSlotIds(string[] slotIds)
        {
            var parts = new string[5];
            for (int k = 0; k < 5; k++)
            {
                parts[k] = slotIds != null && k < slotIds.Length && !string.IsNullOrEmpty(slotIds[k])
                    ? slotIds[k].Replace("|", string.Empty)
                    : string.Empty;
            }
            return string.Join("|", parts);
        }

        private void ReadProfileSnapshot(Action<bool, string> onCompleted)
        {
            try
            {
                FirebaseFirestore.DefaultInstance
                    .Collection("players")
                    .Document(currentUid)
                    .GetSnapshotAsync()
                    .ContinueWithOnMainThread(task =>
                    {
                        _isLoadingCloud = false;
                        _firestoreWarmed = true;
                        if (task.IsFaulted || task.IsCanceled)
                        {
                            Debug.LogWarning($"[FirebaseGameService] Khong tai duoc Firestore: {task.Exception}");
                            onCompleted?.Invoke(false, "Tai that bai (kiem tra mang / Rules).");
                            return;
                        }

                        try
                        {
                            DocumentSnapshot snap = task.Result;
                            if (snap == null || !snap.Exists)
                            {
                                onCompleted?.Invoke(false, "Chua co ban luu Cloud cho UID nay.");
                                return;
                            }

                            if (snap.TryGetValue("displayName", out string loadedName) && !string.IsNullOrWhiteSpace(loadedName))
                                playerName = loadedName;
                            if (snap.TryGetValue("wins", out long w)) cloudWins = Mathf.Max(0, (int)w);
                            if (snap.TryGetValue("losses", out long l)) cloudLosses = Mathf.Max(0, (int)l);
                            if (snap.TryGetValue("matchesPlayed", out long m)) cloudMatchesPlayed = Mathf.Max(0, (int)m);
                            if (snap.TryGetValue("playTimeSeconds", out long pt)) playTimeSeconds = Mathf.Max(0, (int)pt);
                            if (snap.TryGetValue("bestWinStreak", out long bws)) bestWinStreak = Mathf.Max(0, (int)bws);
                            if (snap.TryGetValue("currentWinStreak", out long cws)) currentWinStreak = Mathf.Max(0, (int)cws);

                            SaveLocalStats();

                            if (snap.TryGetValue("equippedSkinIndex", out long skinIdx) && CharacterSkinManager.Instance != null)
                            {
                                CharacterSkinManager.Instance.SetSkin(Mathf.Max(0, (int)skinIdx));
                            }

                            PlayerLoadoutManager loadout = PlayerLoadoutManager.Instance;
                            if (loadout != null)
                            {
                                int activeSetIdx = 0;
                                if (snap.TryGetValue("activeSkillSet", out long cloudSet))
                                {
                                    activeSetIdx = Mathf.Clamp((int)cloudSet - 1, 0, PlayerLoadoutManager.MaxSkillSets - 1);
                                }

                                var bowIds = new string[PlayerLoadoutManager.MaxSkillSets];
                                var skillIds = new string[PlayerLoadoutManager.MaxSkillSets][];

                                // 1. Uu tien doc dinh dang phang moi (set1Bow, set1Skills, ...)
                                bool hasFlatSets = false;
                                for (int s = 0; s < PlayerLoadoutManager.MaxSkillSets; s++)
                                {
                                    if (snap.TryGetValue($"set{s + 1}Bow", out string flatBow))
                                    {
                                        bowIds[s] = flatBow ?? string.Empty;
                                        hasFlatSets = true;
                                    }

                                    if (snap.TryGetValue($"set{s + 1}Skills", out string flatSkills) && flatSkills != null)
                                    {
                                        string[] split = flatSkills.Split('|');
                                        var arr = new string[5];
                                        for (int k = 0; k < 5 && k < split.Length; k++)
                                        {
                                            arr[k] = split[k] ?? string.Empty;
                                        }
                                        skillIds[s] = arr;
                                        hasFlatSets = true;
                                    }
                                }

                                // 2. Fallback doc dinh dang map long nhau cu neu co
                                if (!hasFlatSets && snap.TryGetValue("skillSets", out Dictionary<string, object> setsDict) && setsDict != null)
                                {
                                    for (int s = 0; s < PlayerLoadoutManager.MaxSkillSets; s++)
                                    {
                                        string setKey = $"set{s + 1}";
                                        if (!setsDict.TryGetValue(setKey, out object setObj) || !(setObj is Dictionary<string, object> entry))
                                        {
                                            continue;
                                        }

                                        if (entry.TryGetValue("bowId", out object bowObj) && bowObj != null)
                                        {
                                            bowIds[s] = bowObj.ToString();
                                        }

                                        if (entry.TryGetValue("skills", out object skillsObj) && skillsObj is IList<object> skillList)
                                        {
                                            var arr = new string[5];
                                            for (int k = 0; k < 5 && k < skillList.Count; k++)
                                            {
                                                arr[k] = skillList[k]?.ToString() ?? string.Empty;
                                            }
                                            skillIds[s] = arr;
                                        }
                                    }
                                }

                                loadout.ApplyCloudLoadout(activeSetIdx, bowIds, skillIds);
                            }

                            Debug.Log($"[FirebaseGameService] Da tai va ap dung ho so tu Cloud players/{currentUid}");
                            OnCloudDataUpdated?.Invoke();
                            onCompleted?.Invoke(true, $"Da tai Cloud! (Thang: {cloudWins} | Set {(loadout != null ? loadout.ActiveSkillSet + 1 : 1)})");
                        }
                        catch (Exception innerEx)
                        {
                            Debug.LogError($"[FirebaseGameService] Loi ap dung du lieu Cloud: {innerEx}");
                            Crashlytics.LogException(innerEx);
                            onCompleted?.Invoke(false, "Tai that bai (loi doc du lieu).");
                        }
                    });
            }
            catch (Exception ex)
            {
                _isLoadingCloud = false;
                Debug.LogError($"[FirebaseGameService] Loi goi tai Cloud: {ex}");
                Crashlytics.LogException(ex);
                onCompleted?.Invoke(false, "Tai that bai.");
            }
        }

        private static string GetEquippedBowName()
        {
            if (!PlayerLoadoutManager.HasInstance || PlayerLoadoutManager.Instance.EquippedBow == null)
            {
                return "Default";
            }

            BowData bow = PlayerLoadoutManager.Instance.EquippedBow;
            return !string.IsNullOrEmpty(bow.DisplayName) ? bow.DisplayName : bow.name;
        }
    }
}
