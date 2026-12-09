using System.Collections.Generic;
using AOG.Core.Assets;
using AOG.Core.PubSub;
using AOG.Core.UI;
using UnityEngine;
using ZBase.Foundation.PubSub;
using UnityEngine.UI;



namespace AOG.Duel

{

    /// <summary>

    /// Hiển thị đồng hồ đếm ngược trận đấu bằng bộ số sprite ở vị trí chính giữa 2 thanh máu trên map.

    /// </summary>

    public sealed class MatchTimerDisplayUI : MonoBehaviour

    {

        [Header("Match Manager")]

        [SerializeField] private GameManager matchManager;



        [Header("Sprites Chữ Số (0 đến 9)")]

        [Tooltip("Gán 10 sprite số từ Digit_0 đến Digit_9")]

        [SerializeField] private Sprite[] digitSprites = new Sprite[10];



        [Header("UI Layout")]

        [Tooltip("Vị trí hiển thị ở giữa 2 thanh máu (mặc định X: 0, Y: -50 từ đỉnh màn hình)")]

        [SerializeField] private Vector2 anchoredPosition = new Vector2(0f, -50f);

        [Tooltip("Chiều rộng mỗi chữ số (gấp đôi kích thước cũ)")]

        [SerializeField] private float digitWidth = 88f;

        [Tooltip("Chiều cao mỗi chữ số (gấp đôi kích thước cũ)")]

        [SerializeField] private float digitHeight = 120f;

        [Tooltip("Khoảng cách giữa các chữ số (gần nhau hơn, overlap chặt)")]

        [SerializeField] private float digitSpacing = -48f;



        [Header("Hiển Thị")]

        [Tooltip("Nếu true: chỉ hiển thị số giây (ví dụ: 90, 60, 59... 0). Nếu false: hiển thị mm:ss")]

        [SerializeField] private bool displaySecondsOnly = true;

        [Tooltip("Luôn hiển thị tối thiểu 2 chữ số (ví dụ 09, 08... 00)")]

        [SerializeField] private bool twoDigitsMinimum = true;



        [Header("Container Tự Động")]

        [SerializeField] private RectTransform container;



        private readonly List<Image> digitImages = new List<Image>();

        private int lastDisplayedSeconds = -1;

        private readonly List<ISubscription> subscriptions = new();



        public void BindMatch(GameManager gm, RectTransform targetContainer = null)
        {
            matchManager = gm;
            if (targetContainer != null)
            {
                container = targetContainer;
                CollectDigitImages();
            }
            LoadDefaultSprites();
            EnsureContainer();
            if (matchManager != null)
            {
                UpdateDisplay(Mathf.CeilToInt(matchManager.MatchTimeRemaining));
            }
        }

        private void Awake()

        {

            if (matchManager == null)

            {

                matchManager = GetComponent<GameManager>() ?? FindFirstObjectByType<GameManager>();

            }



            LoadDefaultSprites();

            EnsureContainer();

        }



        private void OnEnable()

        {

            subscriptions.Add(WorldMessenger.Subscriber.Scope<GameplayScope>().Subscribe<MatchTimeChangedMessage>(msg => HandleTimeChanged(msg.Remaining)));

            subscriptions.Add(WorldMessenger.Subscriber.Scope<GameplayScope>().Subscribe<MatchStateChangedMessage>(msg => HandleStateChanged(msg.State)));



            // Ẩn Text timer cũ nếu có trong GameUI để tránh bị đè chữ

            GameUI gameUI = FindFirstObjectByType<GameUI>();

            if (gameUI != null)

            {

                var timerField = typeof(GameUI).GetField("timerText", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

                if (timerField != null)

                {

                    var textObj = timerField.GetValue(gameUI) as TMPro.TMP_Text;

                    if (textObj != null) textObj.gameObject.SetActive(false);

                }

            }

        }



        private void OnDisable()

        {

            for (int i = 0; i < subscriptions.Count; i++) subscriptions[i]?.Dispose();

            subscriptions.Clear();

        }



        private void Start()

        {

            if (matchManager != null)

            {

                UpdateDisplay(Mathf.CeilToInt(matchManager.MatchTimeRemaining));

            }

        }



        private void LoadDefaultSprites()

        {

            bool needLoad = false;

            if (digitSprites == null || digitSprites.Length < 10)

            {

                digitSprites = new Sprite[10];

                needLoad = true;

            }

            else

            {

                for (int i = 0; i < 10; i++)

                {

                    if (digitSprites[i] == null) { needLoad = true; break; }

                }

            }



            if (needLoad)
            {
                for (int i = 0; i < 10; i++)
                {
                    if (digitSprites[i] == null)
                    {
                        digitSprites[i] = AssetLoader.Load<Sprite>($"TimerDigits/Digit_{i}");
                    }
                }
            }
        }

        private void CollectDigitImages()
        {
            if (container == null) return;
            digitImages.Clear();
            for (int i = 0; i < container.childCount; i++)
            {
                Transform child = container.GetChild(i);
                Image img = child.GetComponent<Image>();
                if (img != null)
                {
                    digitImages.Add(img);
                }
            }
        }

        private void EnsureContainer()
        {
            if (container != null)
            {
                if (digitImages.Count == 0 && container.childCount > 0) CollectDigitImages();
                return;
            }

            Transform hudRoot = UIManager.FindActiveHudRoot();
            if (hudRoot == null) return;

            Transform existing = hudRoot.Find("MatchTimerDigitsContainer");
            if (existing != null)
            {
                container = existing.GetComponent<RectTransform>();
                CollectDigitImages();
                return;
            }

            GameObject obj = new GameObject("MatchTimerDigitsContainer", typeof(RectTransform));
            obj.transform.SetParent(hudRoot, false);

            container = obj.GetComponent<RectTransform>();



            container.anchorMin = new Vector2(0.5f, 1f);

            container.anchorMax = new Vector2(0.5f, 1f);

            container.pivot = new Vector2(0.5f, 1f);

            container.anchoredPosition = anchoredPosition;

            container.sizeDelta = new Vector2(300f, digitHeight);

        }



        private void HandleStateChanged(GameState state)

        {

            if (container != null)

            {

                container.gameObject.SetActive(state == GameState.Playing || state == GameState.Countdown || state == GameState.Finished);

            }

        }



        private void HandleTimeChanged(float remaining)

        {

            int seconds = Mathf.CeilToInt(remaining);

            if (seconds != lastDisplayedSeconds)

            {

                lastDisplayedSeconds = seconds;

                UpdateDisplay(seconds);

            }

        }



        public void UpdateDisplay(int totalSeconds)

        {

            EnsureContainer();

            if (container == null) return;



            string textToDisplay;

            if (displaySecondsOnly)

            {

                if (twoDigitsMinimum)

                {

                    textToDisplay = totalSeconds < 10 ? $"0{Mathf.Max(0, totalSeconds)}" : totalSeconds.ToString();

                }

                else

                {

                    textToDisplay = Mathf.Max(0, totalSeconds).ToString();

                }

            }

            else

            {

                int mins = totalSeconds / 60;

                int secs = totalSeconds % 60;

                textToDisplay = $"{mins:00}{secs:00}";

            }



            int charCount = textToDisplay.Length;

            while (digitImages.Count < charCount)

            {

                GameObject digitObj = new GameObject($"Digit_{digitImages.Count}", typeof(RectTransform), typeof(Image));

                digitObj.transform.SetParent(container, false);

                Image img = digitObj.GetComponent<Image>();

                img.raycastTarget = false;

                digitImages.Add(img);

            }



            // Tính toán bề rộng tổng thể để căn giữa

            float totalWidth = charCount * digitWidth + (charCount - 1) * digitSpacing;

            float startX = -totalWidth * 0.5f + digitWidth * 0.5f;



            for (int i = 0; i < digitImages.Count; i++)

            {

                if (i < charCount)

                {

                    digitImages[i].gameObject.SetActive(true);

                    char c = textToDisplay[i];

                    int digitIndex = c - '0';

                    if (digitIndex >= 0 && digitIndex <= 9 && digitIndex < digitSprites.Length && digitSprites[digitIndex] != null)

                    {

                        digitImages[i].sprite = digitSprites[digitIndex];

                        digitImages[i].color = Color.white;

                    }



                    RectTransform rt = digitImages[i].rectTransform;

                    rt.sizeDelta = new Vector2(digitWidth, digitHeight);

                    rt.anchoredPosition = new Vector2(startX + i * (digitWidth + digitSpacing), -digitHeight * 0.5f);

                }

                else

                {

                    digitImages[i].gameObject.SetActive(false);

                }

            }

        }

    }

}

