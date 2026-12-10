using AOG.Core.FirebaseService;
using AOG.Core.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AOG.Duel
{
    /// <summary>
    /// Màn hình Thông Tin Cá Nhân ("My Info"), hiển thị nhân vật 1 bên và bảng thông số thực tế bên phải.
    /// </summary>
    public sealed class InfoScreen : BaseScreen
    {
        public const string ResourceKey = "UI/InfoScreen";

        [Header("Khung & Nền")]
        [SerializeField] private RectTransform contentFrame;
        [SerializeField] private RectTransform patternContainer;
        [SerializeField] private float patternRotationSpeed = 2f;
        [SerializeField] private Button backButton;
        [SerializeField] private RawImage characterPreview;

        [Header("Thẻ Thông Tin & Tài Nguyên Đồng Bộ")]
        [SerializeField] private RectTransform infoCardRoot;
        [SerializeField] private Sprite editButtonSprite;
        [SerializeField] private Sprite statBoxSprite;
        [SerializeField] private TMP_FontAsset fontAsset;
        [SerializeField] private Material outlineMaterial;

        private bool _eventsBound;
        private bool _cardBuilt;
        private bool _isEditingName;

        private TMP_Text _playerNameText;
        private TMP_Text _playerIdText;
        private TMP_Text _accountStatusText;
        private TMP_Text _hpText;
        private TMP_InputField _nameInputField;
        private Button _editButton;
        private TMP_Text _editButtonLabel;

        private TMP_Text _playTimeVal;
        private TMP_Text _matchesVal;
        private TMP_Text _bestStreakVal;
        private TMP_Text _winRateVal;
        private TMP_Text _winsVal;
        private TMP_Text _lossesVal;

        protected override void Awake()
        {
            base.Awake();
            BuildCardContentIfNeeded();
            BindEvents();
        }

        public override void OnShow()
        {
            base.OnShow();
            MenuScreen.FitContentFrameToRoot(transform as RectTransform, contentFrame);
            BuildCardContentIfNeeded();
            BindEvents();

            LobbyCharacterStage.SetStageActive(true);
            if (characterPreview != null)
            {
                characterPreview.texture = LobbyCharacterStage.GetOrCreatePreviewTexture();
                characterPreview.color = Color.white;
            }

            SetEditMode(false);
            RefreshDisplay();

            FirebaseGameService.OnCloudDataUpdated -= RefreshDisplay;
            FirebaseGameService.OnCloudDataUpdated += RefreshDisplay;
        }

        public override void OnHide()
        {
            base.OnHide();
            SetEditMode(false);
            FirebaseGameService.OnCloudDataUpdated -= RefreshDisplay;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            FirebaseGameService.OnCloudDataUpdated -= RefreshDisplay;
        }

        private void OnRectTransformDimensionsChange()
        {
            MenuScreen.FitContentFrameToRoot(transform as RectTransform, contentFrame);
        }

        private void Update()
        {
            if (patternContainer != null && !Mathf.Approximately(patternRotationSpeed, 0f))
            {
                patternContainer.Rotate(0f, 0f, patternRotationSpeed * Time.unscaledDeltaTime, Space.Self);
            }

            if (!IsShowing) return;
            if (UIManager.HasInstance && (UIManager.Instance.IsAnyModalOpen || UIManager.Instance.WasClosedThisFrame))
            {
                return;
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (_isEditingName)
                {
                    SetEditMode(false);
                }
                else
                {
                    CloseScreenBackToMenu();
                }
            }
        }

        private void BindEvents()
        {
            if (_eventsBound) return;
            _eventsBound = true;

            if (backButton != null)
            {
                backButton.onClick.AddListener(CloseScreenBackToMenu);
            }
        }

        private void CloseScreenBackToMenu()
        {
            ButtonAudioManager.PlayClick();
            SetEditMode(false);
            CloseSelf(playAnimation: false);
        }

        private void BuildCardContentIfNeeded()
        {
            if (_cardBuilt || infoCardRoot == null) return;
            _cardBuilt = true;

            if (fontAsset == null && TMP_Settings.defaultFontAsset != null)
            {
                fontAsset = TMP_Settings.defaultFontAsset;
            }

            BuildDecorativeCardBorder(infoCardRoot);

            // 1. Vùng Header: Player Name + Nut EDIT + Player ID + Thanh HP đỏ
            RectTransform headerArea = CreateRect("HeaderArea", infoCardRoot,
                new Vector2(0.06f, 0.57f), new Vector2(0.94f, 0.93f), Vector2.zero, Vector2.zero);

            _playerNameText = CreateLabel("PlayerName", headerArea, "Archer_01", 38f, FontStyles.Bold,
                TextAlignmentOptions.Center, Color.white, true,
                new Vector2(0.03f, 0.62f), new Vector2(0.74f, 0.96f));

            BuildInlineNameInput(headerArea);

            BuildEditButton(headerArea);

            _playerIdText = CreateLabel("PlayerIdText", headerArea, "Player ID : connecting...", 18f, FontStyles.Normal,
                TextAlignmentOptions.Center, new Color(0.96f, 0.96f, 0.96f, 1f), false,
                new Vector2(0.02f, 0.44f), new Vector2(0.75f, 0.61f));
            _playerIdText.enableAutoSizing = true;
            _playerIdText.fontSizeMin = 12f;
            _playerIdText.fontSizeMax = 18f;

            _accountStatusText = CreateLabel("AccountStatusText", headerArea, "Account : Guest (Anonymous)", 16f, FontStyles.Bold,
                TextAlignmentOptions.Center, new Color(1f, 0.86f, 0.45f, 1f), false,
                new Vector2(0.02f, 0.29f), new Vector2(0.75f, 0.44f));

            // Thanh HP mau do giong tham khao
            RectTransform hpBarRect = CreateRect("HpBar", headerArea,
                new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.26f), Vector2.zero, Vector2.zero);
            Image hpBg = hpBarRect.gameObject.AddComponent<Image>();
            hpBg.color = new Color(0.93f, 0.12f, 0.14f, 1f);
            hpBg.raycastTarget = false;

            _hpText = CreateLabel("HpText", hpBarRect, "HP 1000", 26f, FontStyles.Bold,
                TextAlignmentOptions.Center, Color.white, true,
                Vector2.zero, Vector2.one);

            // 2. Bang 6 o thong so thuc te (2 cot x 3 hang)
            RectTransform gridArea = CreateRect("StatsGrid", infoCardRoot,
                new Vector2(0.06f, 0.14f), new Vector2(0.94f, 0.53f), Vector2.zero, Vector2.zero);
            GridLayoutGroup grid = gridArea.gameObject.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            grid.spacing = new Vector2(18f, 14f);
            grid.cellSize = new Vector2(345f, 66f);
            grid.childAlignment = TextAnchor.UpperCenter;

            _playTimeVal = CreateStatTile(gridArea, "Play Time(s)", "0");
            _matchesVal = CreateStatTile(gridArea, "Matches", "0");
            _bestStreakVal = CreateStatTile(gridArea, "Best win streak", "0");
            _winRateVal = CreateStatTile(gridArea, "Win rate", "0%");
            _winsVal = CreateStatTile(gridArea, "Wins", "0");
            _lossesVal = CreateStatTile(gridArea, "Losses", "0");

            // 3. Dong canh bao bao mat ID o duoi cung
            CreateLabel("SecurityNotice", infoCardRoot,
                "Do not share your Player ID with others in order to prevent abuse.",
                16f, FontStyles.Bold, TextAlignmentOptions.Center, new Color(0.95f, 0.95f, 0.95f, 0.95f), false,
                new Vector2(0.04f, 0.03f), new Vector2(0.96f, 0.11f));
        }

        private void BuildDecorativeCardBorder(RectTransform card)
        {
            Color lineColor = new Color(0.95f, 0.90f, 0.90f, 0.85f);
            Color goldColor = new Color(1f, 0.78f, 0.16f, 1f);

            // Vien trang mong 4 canh giong My Info
            CreateBorderEdge("BorderTop", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -2f), Vector2.zero, lineColor);
            CreateBorderEdge("BorderBottom", card, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 2f), lineColor);
            CreateBorderEdge("BorderLeft", card, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(2f, 0f), lineColor);
            CreateBorderEdge("BorderRight", card, new Vector2(1f, 0f), Vector2.one, new Vector2(-2f, 0f), Vector2.zero, lineColor);

            // 4 goc trang tri vang pixel
            CreateCornerBracket(card, true, true, goldColor);
            CreateCornerBracket(card, false, true, goldColor);
            CreateCornerBracket(card, true, false, goldColor);
            CreateCornerBracket(card, false, false, goldColor);
        }

        private void CreateCornerBracket(RectTransform parent, bool left, bool top, Color color)
        {
            float ax = left ? 0f : 1f;
            float ay = top ? 1f : 0f;
            Vector2 anchor = new Vector2(ax, ay);

            float hMinX = left ? -4f : -32f;
            float hMaxX = left ? 32f : 4f;
            float hMinY = top ? -2f : -4f;
            float hMaxY = top ? 4f : 2f;
            CreateBorderEdge($"CornerH_{left}_{top}", parent, anchor, anchor, new Vector2(hMinX, hMinY), new Vector2(hMaxX, hMaxY), color);

            float vMinX = left ? -4f : -2f;
            float vMaxX = left ? 2f : 4f;
            float vMinY = top ? -32f : -4f;
            float vMaxY = top ? 4f : 32f;
            CreateBorderEdge($"CornerV_{left}_{top}", parent, anchor, anchor, new Vector2(vMinX, vMinY), new Vector2(vMaxX, vMaxY), color);
        }

        private void CreateBorderEdge(string objName, RectTransform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            RectTransform rt = CreateRect(objName, parent, anchorMin, anchorMax, offsetMin, offsetMax);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        private void BuildEditButton(RectTransform parent)
        {
            RectTransform btnRect = CreateRect("EditButton", parent,
                new Vector2(0.78f, 0.50f), new Vector2(0.98f, 0.92f), Vector2.zero, Vector2.zero);

            Image btnImg = btnRect.gameObject.AddComponent<Image>();
            if (editButtonSprite != null)
            {
                btnImg.sprite = editButtonSprite;
                btnImg.type = Image.Type.Sliced;
                btnImg.pixelsPerUnitMultiplier = 0.65f;
                btnImg.color = Color.white;
            }
            else
            {
                btnImg.color = new Color(0.96f, 0.72f, 0.12f, 1f);
            }

            _editButton = btnRect.gameObject.AddComponent<Button>();
            _editButton.targetGraphic = btnImg;
            _editButton.onClick.AddListener(HandleEditButtonClicked);

            _editButtonLabel = CreateLabel("Label", btnRect, "EDIT", 26f, FontStyles.Bold,
                TextAlignmentOptions.Center, Color.white, true,
                Vector2.zero, Vector2.one);
        }

        private void BuildInlineNameInput(RectTransform parent)
        {
            RectTransform inputRect = CreateRect("NameInputField", parent,
                new Vector2(0.06f, 0.56f), new Vector2(0.75f, 0.94f), Vector2.zero, Vector2.zero);

            Image bg = inputRect.gameObject.AddComponent<Image>();
            bg.color = new Color(0.09f, 0.03f, 0.04f, 0.92f);

            RectTransform textArea = CreateRect("TextArea", inputRect,
                Vector2.zero, Vector2.one, new Vector2(12f, 4f), new Vector2(-12f, -4f));
            textArea.gameObject.AddComponent<RectMask2D>();

            TMP_Text inputText = CreateLabel("Text", textArea, string.Empty, 32f, FontStyles.Bold,
                TextAlignmentOptions.Center, Color.white, false, Vector2.zero, Vector2.one);

            TMP_Text placeholder = CreateLabel("Placeholder", textArea, "Enter player name...", 26f, FontStyles.Italic,
                TextAlignmentOptions.Center, new Color(0.7f, 0.7f, 0.7f, 0.65f), false, Vector2.zero, Vector2.one);

            _nameInputField = inputRect.gameObject.AddComponent<TMP_InputField>();
            _nameInputField.textViewport = textArea;
            _nameInputField.textComponent = inputText;
            _nameInputField.placeholder = placeholder;
            _nameInputField.characterLimit = 16;
            _nameInputField.onSubmit.AddListener(_ => ConfirmNameEdit());
            inputRect.gameObject.SetActive(false);
        }

        private TMP_Text CreateStatTile(Transform parent, string title, string initialValue)
        {
            GameObject tileObj = new GameObject($"Stat_{title}", typeof(RectTransform), typeof(Image));
            tileObj.transform.SetParent(parent, false);

            Image tileBg = tileObj.GetComponent<Image>();
            if (statBoxSprite != null)
            {
                tileBg.sprite = statBoxSprite;
                tileBg.type = Image.Type.Sliced;
            }
            tileBg.color = new Color(0.16f, 0.04f, 0.05f, 0.78f);
            tileBg.raycastTarget = false;

            RectTransform tileRect = tileObj.GetComponent<RectTransform>();
            CreateLabel("Title", tileRect, title, 20f, FontStyles.Normal,
                TextAlignmentOptions.Center, new Color(0.88f, 0.85f, 0.85f, 1f), false,
                new Vector2(0.05f, 0.52f), new Vector2(0.95f, 0.92f));

            TMP_Text valText = CreateLabel("Value", tileRect, initialValue, 32f, FontStyles.Bold,
                TextAlignmentOptions.Center, Color.white, true,
                new Vector2(0.05f, 0.06f), new Vector2(0.95f, 0.54f));
            return valText;
        }

        private void HandleEditButtonClicked()
        {
            ButtonAudioManager.PlayClick();
            if (!_isEditingName)
            {
                SetEditMode(true);
            }
            else
            {
                ConfirmNameEdit();
            }
        }

        private void SetEditMode(bool editing)
        {
            _isEditingName = editing;
            if (_playerNameText != null) _playerNameText.gameObject.SetActive(!editing);
            if (_nameInputField != null)
            {
                _nameInputField.gameObject.SetActive(editing);
                if (editing)
                {
                    string current = FirebaseGameService.HasInstance ? FirebaseGameService.Instance.PlayerName : "Archer_01";
                    _nameInputField.text = current;
                    _nameInputField.ActivateInputField();
                    _nameInputField.Select();
                }
            }
            if (_editButtonLabel != null)
            {
                _editButtonLabel.text = editing ? "SAVE" : "EDIT";
            }
        }

        private void ConfirmNameEdit()
        {
            string entered = _nameInputField != null ? _nameInputField.text : string.Empty;
            if (FirebaseGameService.HasInstance)
            {
                FirebaseGameService.Instance.SetPlayerName(entered);
            }
            SetEditMode(false);
            RefreshDisplay();
        }

        private void RefreshDisplay()
        {
            if (!_cardBuilt) return;

            string playerName = "Archer_01";
            string uid = "Connecting...";
            int playTime = 0;
            int matches = 0;
            int wins = 0;
            int losses = 0;
            int bestStreak = 0;
            int winRate = 0;

            if (FirebaseGameService.HasInstance)
            {
                var svc = FirebaseGameService.Instance;
                playerName = svc.PlayerName;
                uid = svc.HasSignedIn ? svc.CurrentUid : "Signing in...";
                playTime = svc.PlayTimeSeconds;
                matches = svc.CloudMatchesPlayed;
                wins = svc.CloudWins;
                losses = svc.CloudLosses;
                bestStreak = svc.BestWinStreak;
                winRate = svc.WinRatePercent;
            }

            if (_playerNameText != null) _playerNameText.text = playerName;
            if (_playerIdText != null) _playerIdText.text = $"Player ID : {uid}";
            if (_accountStatusText != null)
            {
                bool linked = FirebaseGameService.HasInstance && FirebaseGameService.Instance.IsGoogleLinked;
                string email = FirebaseGameService.HasInstance ? FirebaseGameService.Instance.GoogleEmail : string.Empty;
                if (linked)
                {
                    _accountStatusText.text = string.IsNullOrEmpty(email) ? "Google : Connected" : $"Google : {email}";
                    _accountStatusText.color = new Color(0.45f, 0.96f, 0.55f, 1f);
                }
                else
                {
                    _accountStatusText.text = "Account : Guest (Anonymous)";
                    _accountStatusText.color = new Color(1f, 0.86f, 0.45f, 1f);
                }
            }
            if (_hpText != null) _hpText.text = "HP 1000";
            if (_playTimeVal != null) _playTimeVal.text = playTime.ToString();
            if (_matchesVal != null) _matchesVal.text = matches.ToString();
            if (_bestStreakVal != null) _bestStreakVal.text = bestStreak.ToString();
            if (_winRateVal != null) _winRateVal.text = $"{winRate}%";
            if (_winsVal != null) _winsVal.text = wins.ToString();
            if (_lossesVal != null) _lossesVal.text = losses.ToString();
        }

        private RectTransform CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            return rt;
        }

        private TMP_Text CreateLabel(
            string name,
            Transform parent,
            string text,
            float fontSize,
            FontStyles style,
            TextAlignmentOptions alignment,
            Color color,
            bool useOutline,
            Vector2 anchorMin,
            Vector2 anchorMax)
        {
            RectTransform rt = CreateRect(name, parent, anchorMin, anchorMax, Vector2.zero, Vector2.zero);
            TextMeshProUGUI tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (fontAsset != null) tmp.font = fontAsset;
            if (useOutline && outlineMaterial != null)
            {
                tmp.fontSharedMaterial = outlineMaterial;
                Material inst = tmp.fontMaterial;
                if (inst != null)
                {
                    inst.EnableKeyword("OUTLINE_ON");
                    inst.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
                    inst.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.2f);
                }
            }

            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.alignment = alignment;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }
    }
}
