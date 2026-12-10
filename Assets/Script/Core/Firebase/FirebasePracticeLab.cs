using System;
using System.Collections.Generic;
using Firebase.Auth;
using Firebase.Crashlytics;
using Firebase.Extensions;
using Firebase.Firestore;
using Firebase.RemoteConfig;
using UnityEngine;

namespace AOG.Core.FirebaseService
{
    /// <summary>
    /// Bang thuc hanh hoc nhanh 4 tinh nang Firebase (Auth, Firestore, Remote Config, Crashlytics)
    /// ngay trong luc Play. Co the tat bang showDebugPanel = false khi khong can test nua.
    /// </summary>
    public sealed class FirebasePracticeLab : MonoBehaviour
    {
        [Header("Hien thi giao dien thuc hanh")]
        [SerializeField] private bool showDebugPanel = false;
        [SerializeField] private bool panelExpanded = false;

        [Header("Du lieu mau de thu Firestore")]
        [SerializeField] private string playerName = "Archer_01";
        [SerializeField] private string equippedBow = "Frostbite";
        [SerializeField] private int wins = 1;

        [Header("Trang thai doc ve tu Firebase")]
        [SerializeField] private string currentUid = "(Chua dang nhap)";
        [SerializeField] private long remoteMatchDuration = 90;
        [SerializeField] private string remoteWelcomeBanner = "Chao mung den voi AOG!";
        [SerializeField] private string statusMessage = "Bam buoc 1 de bat dau";

        private ListenerRegistration _profileListener;
        private bool _isListeningRealtime;
        private bool _remoteDefaultsInitialized;

        private void OnEnable()
        {
            FirebaseBoot.OnFirebaseReady -= SyncFromServices;
            FirebaseBoot.OnFirebaseReady += SyncFromServices;
            FirebaseGameService.OnCloudDataUpdated -= SyncFromServices;
            FirebaseGameService.OnCloudDataUpdated += SyncFromServices;
            SyncFromServices();
        }

        private void OnDisable()
        {
            FirebaseBoot.OnFirebaseReady -= SyncFromServices;
            FirebaseGameService.OnCloudDataUpdated -= SyncFromServices;
        }

        private void Start()
        {
            SyncAuthState();
        }

        private void OnDestroy()
        {
            StopRealtimeListener();
        }

        private void SyncFromServices()
        {
            SyncAuthState();
            if (FirebaseGameService.HasInstance)
            {
                var svc = FirebaseGameService.Instance;
                if (svc.HasFetchedRemoteConfig)
                {
                    remoteMatchDuration = (long)svc.RemoteMatchDuration;
                    remoteWelcomeBanner = svc.RemoteWelcomeBanner;
                }
                if (svc.CloudMatchesPlayed > 0 || svc.CloudWins > 0)
                {
                    wins = svc.CloudWins;
                }
            }
        }

        private void SyncAuthState()
        {
            if (!FirebaseBoot.IsReady) return;
            FirebaseUser user = FirebaseAuth.DefaultInstance.CurrentUser;
            if (user != null)
            {
                currentUid = user.UserId;
                statusMessage = "Da co san phien dang nhap cu";
            }
            else
            {
                currentUid = "(Chua dang nhap)";
            }
        }

        // =====================================================================
        // BAI 1: AUTHENTICATION (Dang nhap Khach lay UID duy nhat)
        // =====================================================================
        public void SignInAnonymous()
        {
            if (!EnsureFirebaseReady()) return;

            FirebaseAuth auth = FirebaseAuth.DefaultInstance;
            if (auth.CurrentUser != null)
            {
                currentUid = auth.CurrentUser.UserId;
                statusMessage = $"Da dang nhap san UID={currentUid}";
                Debug.Log($"[FirebaseAuth] CurrentUser UID = {currentUid}");
                return;
            }

            statusMessage = "Dang dang nhap Anonymous...";
            auth.SignInAnonymouslyAsync().ContinueWithOnMainThread(task =>
            {
                if (task.IsFaulted || task.IsCanceled)
                {
                    statusMessage = "Loi Auth (kiem tra da bat Anonymous tren Web chua)";
                    Debug.LogError($"[FirebaseAuth] Loi: {task.Exception}");
                    return;
                }

                currentUid = task.Result.User.UserId;
                statusMessage = $"Dang nhap thanh cong! UID={currentUid}";
                Debug.Log($"<color=cyan>[FirebaseAuth] Dang nhap Khach thanh cong! UID = {currentUid}</color>");
            });
        }

        public void SignOutUser()
        {
            if (!EnsureFirebaseReady()) return;
            StopRealtimeListener();
            FirebaseAuth.DefaultInstance.SignOut();
            currentUid = "(Chua dang nhap)";
            statusMessage = "Da dang xuat";
            Debug.Log("[FirebaseAuth] Da SignOut.");
        }

        // =====================================================================
        // BAI 2: CLOUD FIRESTORE (Ghi / Doc / Nghe Realtime players/{uid})
        // =====================================================================
        public void SaveProfileToFirestore()
        {
            if (!EnsureSignedIn(out string uid)) return;

            DocumentReference docRef = FirebaseFirestore.DefaultInstance
                .Collection("players")
                .Document(uid);

            var data = new Dictionary<string, object>
            {
                { "displayName", playerName },
                { "equippedBow", equippedBow },
                { "wins", wins },
                { "updatedAt", FieldValue.ServerTimestamp }
            };

            statusMessage = "Dang ghi len Firestore...";
            docRef.SetAsync(data, SetOptions.MergeAll).ContinueWithOnMainThread(task =>
            {
                if (task.IsFaulted || task.IsCanceled)
                {
                    statusMessage = "Loi ghi Firestore (kiem tra Rules/Test mode)";
                    Debug.LogError($"[Firestore] Loi ghi: {task.Exception}");
                    return;
                }

                statusMessage = $"Da luu players/{uid} (wins={wins})";
                Debug.Log($"<color=lime>[Firestore] Ghi thanh cong vao players/{uid}</color>");
            });
        }

        public void LoadProfileFromFirestore()
        {
            if (!EnsureSignedIn(out string uid)) return;

            statusMessage = "Dang doc tu Firestore...";
            FirebaseFirestore.DefaultInstance
                .Collection("players")
                .Document(uid)
                .GetSnapshotAsync()
                .ContinueWithOnMainThread(task =>
                {
                    if (task.IsFaulted || task.IsCanceled)
                    {
                        statusMessage = "Loi doc Firestore";
                        Debug.LogError($"[Firestore] Loi doc: {task.Exception}");
                        return;
                    }

                    ApplySnapshot(task.Result, "Doc 1 lan");
                });
        }

        public void ToggleRealtimeListener()
        {
            if (_isListeningRealtime)
            {
                StopRealtimeListener();
                statusMessage = "Da tat nghe Realtime";
                return;
            }

            if (!EnsureSignedIn(out string uid)) return;

            DocumentReference docRef = FirebaseFirestore.DefaultInstance
                .Collection("players")
                .Document(uid);

            _profileListener = docRef.Listen(snapshot =>
            {
                ApplySnapshot(snapshot, "Realtime");
            });

            _isListeningRealtime = true;
            statusMessage = "Dang bat nghe Realtime! Thu sua so tren Web Console xem";
            Debug.Log($"[Firestore] Bat Listen realtime cho players/{uid}");
        }

        private void StopRealtimeListener()
        {
            _profileListener?.Stop();
            _profileListener = null;
            _isListeningRealtime = false;
        }

        private void ApplySnapshot(DocumentSnapshot snap, string sourceTag)
        {
            if (snap == null || !snap.Exists)
            {
                statusMessage = $"[{sourceTag}] Chua co document nao cho UID nay (bam Buoc 2 de tao)";
                return;
            }

            if (snap.TryGetValue("displayName", out string loadedName)) playerName = loadedName;
            if (snap.TryGetValue("equippedBow", out string loadedBow)) equippedBow = loadedBow;
            if (snap.TryGetValue("wins", out long loadedWins)) wins = (int)loadedWins;

            statusMessage = $"[{sourceTag}] Name={playerName}, Bow={equippedBow}, Wins={wins}";
            Debug.Log($"<color=lime>[Firestore - {sourceTag}] {statusMessage}</color>");
        }

        // =====================================================================
        // BAI 3: REMOTE CONFIG (Tai tham so tu xa khong can build lai)
        // =====================================================================
        public void FetchRemoteConfig()
        {
            if (!EnsureFirebaseReady()) return;

            FirebaseRemoteConfig rc = FirebaseRemoteConfig.DefaultInstance;
            statusMessage = "Dang tai Remote Config...";

            if (!_remoteDefaultsInitialized)
            {
                var defaults = new Dictionary<string, object>
                {
                    { "match_duration", 90L },
                    { "welcome_banner", "Chao mung den voi AOG!" }
                };

                rc.SetDefaultsAsync(defaults).ContinueWithOnMainThread(_ =>
                {
                    _remoteDefaultsInitialized = true;
                    DoFetchAndActivate(rc);
                });
            }
            else
            {
                DoFetchAndActivate(rc);
            }
        }

        private void DoFetchAndActivate(FirebaseRemoteConfig rc)
        {
            // TimeSpan.Zero chi dung khi DEV/hoc de tai gia tri moi ngay lap tuc khong bi cache
            rc.FetchAsync(TimeSpan.Zero).ContinueWithOnMainThread(fetchTask =>
            {
                if (!fetchTask.IsCompletedSuccessfully)
                {
                    statusMessage = "Loi Fetch Remote Config";
                    Debug.LogError($"[RemoteConfig] Loi Fetch: {fetchTask.Exception}");
                    return;
                }

                rc.ActivateAsync().ContinueWithOnMainThread(_ =>
                {
                    remoteMatchDuration = rc.GetValue("match_duration").LongValue;
                    remoteWelcomeBanner = rc.GetValue("welcome_banner").StringValue;
                    statusMessage = $"Remote Config: duration={remoteMatchDuration}s | banner=\"{remoteWelcomeBanner}\"";
                    Debug.Log($"<color=yellow>[RemoteConfig] {statusMessage}</color>");
                });
            });
        }

        // =====================================================================
        // BAI 4: CRASHLYTICS (Ghi log hanh vi & Non-Fatal Exception)
        // =====================================================================
        public void TestCrashlyticsNonFatal()
        {
            if (!EnsureFirebaseReady()) return;

            Crashlytics.ReportUncaughtExceptionsAsFatal = true;
            if (!string.IsNullOrEmpty(currentUid) && !currentUid.StartsWith("("))
            {
                Crashlytics.SetUserId(currentUid);
            }
            Crashlytics.SetCustomKey("equipped_bow", equippedBow);
            Crashlytics.SetCustomKey("test_wins", wins.ToString());
            Crashlytics.Log("Nguoi choi vua bam nut Test Crashlytics trong FirebasePracticeLab");
            Crashlytics.LogException(new Exception($"[Test Non-Fatal] Bow={equippedBow}, Wins={wins}"));

            statusMessage = "Da ghi log & Non-Fatal len Crashlytics! (Len Web chi thay khi chay APK/Mobile)";
            Debug.Log("<color=orange>[Crashlytics] Da goi SetUserId + SetCustomKey + Log + LogException.</color>");
        }

        public void TestFatalCrashOnMobile()
        {
            if (!EnsureFirebaseReady()) return;

            Crashlytics.ReportUncaughtExceptionsAsFatal = true;
            if (!string.IsNullOrEmpty(currentUid) && !currentUid.StartsWith("("))
            {
                Crashlytics.SetUserId(currentUid);
            }
            Crashlytics.SetCustomKey("equipped_bow", equippedBow);
            Crashlytics.Log("Nguoi choi bam nut Test Fatal Crash trong FirebasePracticeLab");

#if UNITY_EDITOR
            statusMessage = "Chi kich hoat Crash sap app tren ban build APK dien thoai!";
            Debug.LogWarning("[Crashlytics] ForceCrash bi chan trong Unity Editor de tranh treo Editor.");
#else
            UnityEngine.Diagnostics.Utils.ForceCrash(UnityEngine.Diagnostics.ForcedCrashCategory.Abort);
#endif
        }

        private bool EnsureFirebaseReady()
        {
            if (FirebaseBoot.IsReady) return true;
            statusMessage = "FirebaseBoot chua san sang! Cho 1 giay roi thu lai.";
            Debug.LogWarning("[FirebasePracticeLab] FirebaseBoot.IsReady == false");
            return false;
        }

        private bool EnsureSignedIn(out string uid)
        {
            uid = null;
            if (!EnsureFirebaseReady()) return false;

            FirebaseUser user = FirebaseAuth.DefaultInstance.CurrentUser;
            if (user == null)
            {
                statusMessage = "Ban chua dang nhap! Hay bam Buoc 1 truoc.";
                return false;
            }

            uid = user.UserId;
            currentUid = uid;
            return true;
        }

        // =====================================================================
        // GIAO DIEN THUC HANH NHO GOC TREN-TRAI KHI PLAY
        // =====================================================================
        private void OnGUI()
        {
            if (!showDebugPanel) return;

            Matrix4x4 oldMatrix = GUI.matrix;
            float uiScale = Mathf.Clamp(Screen.height / 720f, 1f, 3f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f));

            if (!panelExpanded)
            {
                if (GUI.Button(new Rect(12f, 12f, 190f, 36f), "Mo Bang Test Firebase"))
                {
                    panelExpanded = true;
                }
                GUI.matrix = oldMatrix;
                return;
            }

            GUILayout.BeginArea(new Rect(12f, 12f, 410f, 575f), "Firebase Practice Lab", GUI.skin.window);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Firebase Ready: {(FirebaseBoot.IsReady ? "OK" : "Dang cho...")}");
            if (GUILayout.Button("Thu gon", GUILayout.Width(80f))) panelExpanded = false;
            GUILayout.EndHorizontal();

            GUILayout.Label($"UID: {currentUid}");
            GUILayout.Label($"Trang thai: {statusMessage}");
            GUILayout.Space(6f);

            GUILayout.Label("--- 1. AUTHENTICATION ---");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("1. Dang nhap Khach")) SignInAnonymous();
            if (GUILayout.Button("Dang xuat", GUILayout.Width(90f))) SignOutUser();
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.Label("--- 2. FIRESTORE (players/{uid}) ---");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Ten:", GUILayout.Width(55f));
            playerName = GUILayout.TextField(playerName);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Cung:", GUILayout.Width(55f));
            equippedBow = GUILayout.TextField(equippedBow);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Thang (wins): {wins}");
            if (GUILayout.Button("+1 Win", GUILayout.Width(80f))) wins++;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("2. Luu len Cloud")) SaveProfileToFirestore();
            if (GUILayout.Button("3. Doc tu Cloud")) LoadProfileFromFirestore();
            GUILayout.EndHorizontal();

            if (GUILayout.Button(_isListeningRealtime ? "4. Tat Nghe Realtime" : "4. Bat Nghe Realtime (Listen)"))
            {
                ToggleRealtimeListener();
            }

            GUILayout.Space(6f);
            GUILayout.Label("--- 3. REMOTE CONFIG ---");
            GUILayout.Label($"match_duration = {remoteMatchDuration}s | banner = {remoteWelcomeBanner}");
            if (GUILayout.Button("5. Tai Remote Config")) FetchRemoteConfig();

            GUILayout.Space(6f);
            GUILayout.Label("--- 4. CRASHLYTICS ---");
            if (GUILayout.Button("6. Gui Log + Non-Fatal Crashlytics")) TestCrashlyticsNonFatal();
            if (GUILayout.Button("7. Test Fatal Crash (Chi dung tren APK)")) TestFatalCrashOnMobile();

            GUILayout.EndArea();
            GUI.matrix = oldMatrix;
        }
    }
}
