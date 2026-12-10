using AOG.Core.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AOG.Duel
{
    /// <summary>
    /// Popup PVP hiện ngay trên màn Menu: LOCAL (2 người chơi chung 1 máy) hoặc ONLINE (2 máy qua mạng, tạo/nhập mã phòng).
    /// Giao diện dựng bằng code theo phong cách thẻ "My Info": nền đỏ sẫm trong suốt, viền trắng mảnh, 4 góc vàng.
    /// </summary>
    public sealed class PvpModal : BaseModal
    {
        public const string ResourceKey = "UI/PvpModal";

        private enum Stage { Mode, Online }

        [SerializeField] private TMP_FontAsset fontAsset;
        [SerializeField] private Material outlineMaterial;
        [SerializeField] private Sprite buttonSprite;

        private RectTransform _frame;
        private RectTransform _card;
        private TMP_Text _titleText;
        private TMP_Text _statusText;
        private TMP_Text _codeText;
        private GameObject _modePanel;
        private GameObject _onlinePanel;
        private GameObject _roomPanel;
        private Button _localButton;
        private Button _onlineButton;
        private Button _createButton;
        private Button _joinButton;
        private Button _backButton;
        private Button _cancelButton;
        private TMP_InputField _codeInput;
        private OnlineMatchService _service;
        private Stage _stage = Stage.Mode;
        private bool _built;

        private static readonly Color CardColor = new Color(0.17f, 0.03f, 0.05f, 0.99f);
        private static readonly Color LineColor = new Color(0.95f, 0.90f, 0.90f, 0.85f);
        private static readonly Color GoldColor = new Color(1f, 0.78f, 0.16f, 1f);
        private static readonly Color SoftWhite = new Color(0.92f, 0.92f, 0.95f, 1f);

        protected override void Awake()
        {
            base.Awake();
            BuildIfNeeded();
        }

        public override void OnShow()
        {
            base.OnShow();
            BuildIfNeeded();
            MenuScreen.FitContentFrameToRoot(transform as RectTransform, _frame);
            PlaceOverModeButtons();

            _stage = Stage.Mode;
            _service = OnlineMatchService.GetOrCreate();
            if (_service.IsBusy) _service.LeaveRoomAndReset();
            _service.Changed -= Refresh;
            _service.Changed += Refresh;
            if (_codeInput != null) _codeInput.text = string.Empty;
            Refresh();
        }

        public override void OnHide()
        {
            if (_service != null)
            {
                _service.Changed -= Refresh;
                // Đóng popup thì hủy phòng đang chờ; nhưng nếu đang vào trận (popup bị đóng do chuyển cảnh) thì giữ nguyên.
                if (_service.Phase != OnlinePhase.Starting && _service.Phase != OnlinePhase.InMatch)
                {
                    _service.LeaveRoomAndReset();
                }
            }
            base.OnHide();
        }

        protected override void OnDestroy()
        {
            if (_service != null) _service.Changed -= Refresh;
            base.OnDestroy();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            if (!_built) return;
            MenuScreen.FitContentFrameToRoot(transform as RectTransform, _frame);
            PlaceOverModeButtons();
        }

        /// <summary>Đặt thẻ chồng khít lên cụm nút TIP / PVE / PVP để che chúng đi (nếu không tìm thấy thì ở giữa màn hình).</summary>
        private void PlaceOverModeButtons()
        {
            if (_card == null || _frame == null) return;

            MenuScreen menu = MenuScreen.ActiveInstance;
            if (menu != null && menu.TryGetModeButtonsBounds(out Bounds worldBounds))
            {
                Vector3 local = _frame.InverseTransformPoint(worldBounds.center);
                _card.anchoredPosition = new Vector2(local.x, local.y);
            }
            else
            {
                _card.anchoredPosition = Vector2.zero;
            }
        }

        // ================== Hành động ==================

        private void HandleLocal()
        {
            ButtonAudioManager.PlayMatchClick();
            MenuScreen.StartLocalPvpMatch();
        }

        private void HandleOnline()
        {
            ButtonAudioManager.PlayClick();
            _stage = Stage.Online;
            Refresh();
        }

        private void HandleCreate()
        {
            ButtonAudioManager.PlayClick();
            if (_service != null) _service.CreateRoom();
        }

        private void HandleJoin()
        {
            ButtonAudioManager.PlayClick();
            if (_service != null && _codeInput != null) _service.JoinRoom(_codeInput.text);
        }

        private void HandleBackToMode()
        {
            ButtonAudioManager.PlayClick();
            if (_service != null) _service.LeaveRoomAndReset();
            _stage = Stage.Mode;
            Refresh();
        }

        private void HandleCancelRoom()
        {
            ButtonAudioManager.PlayClick();
            if (_service != null) _service.LeaveRoomAndReset();
            Refresh();
        }

        private void HandleClose()
        {
            ButtonAudioManager.PlayClick();
            CloseSelf(playAnimation: false);
        }

        // ================== Làm mới theo trạng thái ==================

        private void Refresh()
        {
            if (!_built) return;

            OnlinePhase phase = _service != null ? _service.Phase : OnlinePhase.Idle;
            bool inRoom = phase == OnlinePhase.WaitingOpponent ||
                          phase == OnlinePhase.Exchanging ||
                          phase == OnlinePhase.Starting;
            bool busy = phase != OnlinePhase.Idle;

            _modePanel.SetActive(_stage == Stage.Mode && !inRoom);
            _onlinePanel.SetActive(_stage == Stage.Online && !inRoom);
            _roomPanel.SetActive(inRoom);

            _titleText.text = inRoom ? "ROOM" : (_stage == Stage.Online ? "ONLINE" : "PVP");

            _createButton.interactable = !busy;
            _joinButton.interactable = !busy;
            _backButton.interactable = !busy;
            if (_codeInput != null) _codeInput.interactable = !busy;
            _cancelButton.interactable = phase != OnlinePhase.Starting;

            bool showStatus = _stage == Stage.Online || inRoom;
            _statusText.gameObject.SetActive(showStatus);
            if (showStatus)
            {
                string status = _service != null ? _service.Status : string.Empty;
                _statusText.text = string.IsNullOrEmpty(status)
                    ? "Tạo phòng rồi gửi mã cho bạn bè, hoặc nhập mã của bạn bè."
                    : status;
            }

            if (inRoom && _service != null) _codeText.text = _service.RoomCode;
        }

        // ================== Dựng giao diện ==================

        private void BuildIfNeeded()
        {
            if (_built) return;
            _built = true;

            if (fontAsset == null && TMP_Settings.defaultFontAsset != null)
            {
                fontAsset = TMP_Settings.defaultFontAsset;
            }

            RectTransform root = transform as RectTransform;
            _frame = CreateFixed("ContentFrame", root, Vector2.zero, new Vector2(1920f, 1080f));

            // Thẻ phủ lên đúng cụm 3 nút TIP / PVE / PVP của Menu (mỗi nút 324x108, cách nhau 36): cao ~396, rộng 324.
            // Vị trí thật được đặt lại theo nút ở PlaceOverModeButtons() mỗi lần mở.
            Vector2 cardSize = new Vector2(364f, 440f);
            _card = CreateFixed("Card", _frame, Vector2.zero, cardSize);
            RectTransform card = _card;
            Image cardImage = card.gameObject.AddComponent<Image>();
            cardImage.color = CardColor;
            BuildBorder(card);

            _titleText = CreateLabel("Title", card, "PVP", 50f, FontStyles.Bold, Color.white, true,
                new Vector2(0f, 176f), new Vector2(280f, 60f));

            _statusText = CreateLabel("Status", card, string.Empty, 18f, FontStyles.Normal, SoftWhite, false,
                new Vector2(0f, 128f), new Vector2(330f, 44f));
            _statusText.textWrappingMode = TextWrappingModes.Normal;

            // --- Chọn chế độ: 2 nút xếp dọc, đúng cỡ nút Menu ---
            _modePanel = CreateFixed("ModePanel", card, Vector2.zero, cardSize).gameObject;
            RectTransform mode = _modePanel.transform as RectTransform;
            _localButton = CreateModeButton(mode, "LocalButton", "LOCAL", "1 máy", new Vector2(0f, 30f), HandleLocal);
            _onlineButton = CreateModeButton(mode, "OnlineButton", "ONLINE", "2 máy", new Vector2(0f, -100f), HandleOnline);

            // --- Online: tạo / vào phòng ---
            _onlinePanel = CreateFixed("OnlinePanel", card, Vector2.zero, cardSize).gameObject;
            RectTransform online = _onlinePanel.transform as RectTransform;
            _createButton = CreateFlatButton("CreateButton", online, "CREATE ROOM", new Vector2(0f, 60f), new Vector2(300f, 70f),
                new Color(0.12f, 0.54f, 0.30f, 1f), HandleCreate);
            CreateLabel("OrLabel", online, "hoặc nhập mã phòng", 18f, FontStyles.Normal, SoftWhite, false,
                new Vector2(0f, 0f), new Vector2(300f, 30f));
            _codeInput = CreateCodeInput(online, new Vector2(-68f, -60f), new Vector2(170f, 58f));
            _joinButton = CreateFlatButton("JoinButton", online, "JOIN", new Vector2(92f, -60f), new Vector2(112f, 58f),
                new Color(0.12f, 0.42f, 0.78f, 1f), HandleJoin);
            _backButton = CreateFlatButton("BackButton", online, "BACK", new Vector2(0f, -135f), new Vector2(140f, 42f),
                new Color(0.25f, 0.28f, 0.36f, 1f), HandleBackToMode);

            // --- Đã vào phòng ---
            _roomPanel = CreateFixed("RoomPanel", card, Vector2.zero, cardSize).gameObject;
            RectTransform room = _roomPanel.transform as RectTransform;
            CreateLabel("CodeCaption", room, "ROOM CODE", 22f, FontStyles.Bold, SoftWhite, true,
                new Vector2(0f, 70f), new Vector2(300f, 32f));
            _codeText = CreateLabel("CodeValue", room, "-----", 76f, FontStyles.Bold, GoldColor, true,
                new Vector2(0f, 0f), new Vector2(340f, 96f));
            _cancelButton = CreateFlatButton("CancelButton", room, "CANCEL", new Vector2(0f, -100f), new Vector2(220f, 60f),
                new Color(0.62f, 0.14f, 0.16f, 1f), HandleCancelRoom);

            // --- Nút đóng ---
            Button closeButton = CreateFlatButton("CloseButton", card, "X", new Vector2(150f, 190f), new Vector2(34f, 34f),
                new Color(0.25f, 0.06f, 0.08f, 1f), HandleClose);
            RoundIconButton.Apply(closeButton, 56f, 1.6f, RoundIconButton.CloseRed);

            _onlinePanel.SetActive(false);
            _roomPanel.SetActive(false);
        }

        private void BuildBorder(RectTransform card)
        {
            // Viền trắng mảnh 4 cạnh
            CreateBar("BorderTop", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -2f), Vector2.zero, LineColor);
            CreateBar("BorderBottom", card, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 2f), LineColor);
            CreateBar("BorderLeft", card, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(2f, 0f), LineColor);
            CreateBar("BorderRight", card, new Vector2(1f, 0f), Vector2.one, new Vector2(-2f, 0f), Vector2.zero, LineColor);

            // 4 góc trang trí vàng
            CreateCorner(card, true, true);
            CreateCorner(card, false, true);
            CreateCorner(card, true, false);
            CreateCorner(card, false, false);
        }

        private void CreateCorner(RectTransform parent, bool left, bool top)
        {
            Vector2 anchor = new Vector2(left ? 0f : 1f, top ? 1f : 0f);

            float hMinX = left ? -4f : -34f;
            float hMaxX = left ? 34f : 4f;
            float hMinY = top ? -2f : -4f;
            float hMaxY = top ? 4f : 2f;
            CreateBar($"CornerH_{left}_{top}", parent, anchor, anchor, new Vector2(hMinX, hMinY), new Vector2(hMaxX, hMaxY), GoldColor);

            float vMinX = left ? -4f : -2f;
            float vMaxX = left ? 2f : 4f;
            float vMinY = top ? -34f : -4f;
            float vMaxY = top ? 4f : 34f;
            CreateBar($"CornerV_{left}_{top}", parent, anchor, anchor, new Vector2(vMinX, vMinY), new Vector2(vMaxX, vMaxY), GoldColor);
        }

        private static void CreateBar(string name, RectTransform parent, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            Image image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private static RectTransform CreateStretch(string name, RectTransform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        private static RectTransform CreateFixed(string name, RectTransform parent, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            return rt;
        }

        private TMP_Text CreateLabel(string name, RectTransform parent, string text, float size, FontStyles style,
            Color color, bool outline, Vector2 anchoredPos, Vector2 boxSize)
        {
            RectTransform rt = CreateFixed(name, parent, anchoredPos, boxSize);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (fontAsset != null) tmp.font = fontAsset;
            if (outline && outlineMaterial != null)
            {
                tmp.fontSharedMaterial = outlineMaterial;
                Material instance = tmp.fontMaterial;
                if (instance != null)
                {
                    instance.EnableKeyword("OUTLINE_ON");
                    instance.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
                    instance.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.2f);
                }
            }

            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            return tmp;
        }

        /// <summary>Nút lớn dùng sprite vàng giống nút EDIT của My Info, chữ trắng viền đen như các nút Menu.</summary>
        private Button CreateModeButton(RectTransform parent, string name, string label, string subLabel,
            Vector2 anchoredPos, UnityEngine.Events.UnityAction onClick)
        {
            RectTransform rt = CreateFixed(name, parent, anchoredPos, new Vector2(324f, 108f));
            Image image = rt.gameObject.AddComponent<Image>();
            if (buttonSprite != null)
            {
                image.sprite = buttonSprite;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 0.65f;
                image.color = Color.white;
            }
            else
            {
                image.color = new Color(0.96f, 0.72f, 0.12f, 1f);
            }

            Button button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);

            CreateLabel("Text", rt, label, 44f, FontStyles.Bold, Color.white, true,
                new Vector2(0f, 14f), new Vector2(300f, 56f));
            CreateLabel("SubText", rt, subLabel, 24f, FontStyles.Bold, Color.white, true,
                new Vector2(0f, -26f), new Vector2(300f, 32f));
            return button;
        }

        private Button CreateFlatButton(string name, RectTransform parent, string label, Vector2 anchoredPos, Vector2 size,
            Color color, UnityEngine.Events.UnityAction onClick)
        {
            RectTransform rt = CreateFixed(name, parent, anchoredPos, size);
            Image image = rt.gameObject.AddComponent<Image>();
            image.color = color;

            Outline border = rt.gameObject.AddComponent<Outline>();
            border.effectColor = new Color(1f, 1f, 1f, 0.6f);
            border.effectDistance = new Vector2(2f, -2f);

            Button button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);

            float fontSize = Mathf.Min(44f, size.y * 0.45f);
            TMP_Text text = CreateLabel("Text", rt, label, fontSize, FontStyles.Bold, Color.white, true, Vector2.zero, size);
            text.enableAutoSizing = true;
            text.fontSizeMin = 18f;
            text.fontSizeMax = fontSize;
            return button;
        }

        private TMP_InputField CreateCodeInput(RectTransform parent, Vector2 anchoredPos, Vector2 size)
        {
            RectTransform rt = CreateFixed("CodeInput", parent, anchoredPos, size);
            Image bg = rt.gameObject.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.02f, 0.03f, 0.95f);
            Outline border = rt.gameObject.AddComponent<Outline>();
            border.effectColor = GoldColor;
            border.effectDistance = new Vector2(2f, -2f);

            RectTransform area = CreateStretch("TextArea", rt);
            area.offsetMin = new Vector2(12f, 6f);
            area.offsetMax = new Vector2(-12f, -6f);
            area.gameObject.AddComponent<RectMask2D>();

            RectTransform textRt = CreateStretch("Text", area);
            var text = textRt.gameObject.AddComponent<TextMeshProUGUI>();
            if (fontAsset != null) text.font = fontAsset;
            text.fontSize = 34f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;

            RectTransform holderRt = CreateStretch("Placeholder", area);
            var placeholder = holderRt.gameObject.AddComponent<TextMeshProUGUI>();
            if (fontAsset != null) placeholder.font = fontAsset;
            placeholder.text = "CODE";
            placeholder.fontSize = 24f;
            placeholder.fontStyle = FontStyles.Italic;
            placeholder.alignment = TextAlignmentOptions.Center;
            placeholder.color = new Color(0.7f, 0.7f, 0.7f, 0.6f);
            placeholder.raycastTarget = false;

            TMP_InputField field = rt.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = placeholder;
            field.characterLimit = 5;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.contentType = TMP_InputField.ContentType.Alphanumeric;
            field.onValueChanged.AddListener(value =>
            {
                string upper = value.ToUpperInvariant();
                if (upper != value) field.SetTextWithoutNotify(upper);
            });
            field.onSubmit.AddListener(_ => HandleJoin());
            return field;
        }
    }
}
