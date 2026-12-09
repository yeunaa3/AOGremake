# Kiến trúc Core & Công nghệ Dự án AOGremake

> **Mục đích file này**: Tài liệu sống tóm tắt toàn bộ kiến trúc kỹ thuật, luồng chạy chính, quy ước thiết kế và vị trí các file core trong dự án `AOGremake` để đọc lại hoặc mở rộng nhanh chóng.
>
> **Quy ước cập nhật**: Sau **mỗi lần nâng cấp, thêm tính năng, đổi cấu trúc Scene/Prefab hoặc sửa luồng core**, cần cập nhật lại mục liên quan trong file này và ghi thêm 1 dòng vào mục **8. Lịch sử cập nhật**.

---

## 1. Bức tranh tổng thể & Các công nghệ Core đang dùng

Dự án chạy trên **Unity 6 (`6000.3.21f1`)**, sử dụng 4 thư viện/mẫu kiến trúc cốt lõi để tách rời logic game khỏi giao diện và tối ưu hiệu năng:

| Công nghệ / Pattern | Vai trò trong game | File / Thành phần chính |
|---|---|---|
| **ZBase.Foundation.PubSub** | Hệ thống sự kiện (loa phát thanh nội bộ) theo từng `Scope` giúp các script nói chuyện với nhau mà không cần kéo tham chiếu chéo | [WorldMessenger.cs](Assets/Script/Core/PubSub/WorldMessenger.cs), [GameMessages.cs](Assets/Script/Duel/Core/GameMessages.cs), [UIMessages.cs](Assets/Script/Core/UI/UIMessages.cs) |
| **ZBase.UnityScreenNavigator** | Điều phối cửa sổ UI phân tầng (`Screen` → `Modal` → `Activity`) kèm stack popup, backdrop và lifecycle chuẩn | [UIManager.cs](Assets/Script/Core/UI/UIManager.cs), [BaseScreen.cs](Assets/Script/Core/UI/BaseScreen.cs), [BaseModal.cs](Assets/Script/Core/UI/BaseModal.cs), [BaseActivity.cs](Assets/Script/Core/UI/BaseActivity.cs) |
| **Cysharp UniTask** | Bất đồng bộ nhẹ (`async/await`) không tạo rác GC thay cho Coroutine nặng ở tầng UI/chuyển cảnh | Dùng trong `UIManager`, `StageController`, `BaseModal`, `BaseActivity`, `SettingsModal`, `TutorialMatchController` |
| **Object Pooling + Asset Cache** | Mượn/trả Prefab hiệu ứng & mũi tên tái sử dụng thay vì `Instantiate`/`Destroy` liên tục | [PoolManager.cs](Assets/Script/Core/Pool/PoolManager.cs), [GameObjectPool.cs](Assets/Script/Core/Pool/GameObjectPool.cs), [AssetLoader.cs](Assets/Script/Core/Assets/AssetLoader.cs) |

```mermaid
flowchart LR
    Data["ScriptableObject + PlayerPrefs<br/>(Loadout, Skin, Keybind, Mode)"] --> Gameplay["StageController & Screen Controllers<br/>(Main.unity, Start/Menu/Loadout, GameManager)"]
    Gameplay -- "Publish(Message)" --> PubSub["WorldMessenger (PubSub)<br/>UIScope / GameplayScope / LoadoutScope<br/>SettingsScope / TutorialScope"]
    PubSub -- "Subscribe(Handler)" --> UI["UIManager 3 Ngăn (Overlay)<br/>(StartScreen, MenuScreen, LoadoutScreen,<br/>BattleHudScreen, SettingsModal, Tutorial/Help)"]
    PubSub -- "Subscribe" --> HUD["BattleHudScreen Prefab<br/>(PauseHudButton, HealthUI, Timer, Countdown)"]
    Pool["PoolManager & AssetLoader<br/>(Resources/)"] --> Gameplay
    Pool --> VFX["Mũi tên, Hiệu ứng & Arena Prefabs"]
```

---

## 2. Hệ thống sự kiện PubSub (`WorldMessenger`)

- **Nguyên lý**: Mọi tin nhắn đều là `readonly struct` implement `IMessage` (tránh cấp phát bộ nhớ heap). Bên phát chỉ gọi `WorldMessenger.Publisher.Scope<TScope>().Publish(...)`, bên nghe giữ `ISubscription` và gọi `.Dispose()` khi tắt/hủy để tránh leak.
- **Logger yên lặng**: Dùng `WorldMessenger.QuietLogger` cho các phát tin tùy chọn giữa nhiều scene (bỏ warning khi chưa có người nghe, vẫn log `Error`/`Exception`).

### Bảng phân kênh (`Scope`) hiện có

| Scope | Định nghĩa tại | Các Message chính | Người phát / Người nghe |
|---|---|---|---|
| `UIScope` | [UIMessages.cs](Assets/Script/Core/UI/UIMessages.cs) | `ShowModalMessage`, `HideModalMessage`, `HideAllModalsMessage`, `ShowScreenMessage`, `HideScreenMessage`, `ShowActivityMessage`, `HideActivityMessage`, `BackKeyMessage`, `ModalVisibilityChangedMessage` | Mọi controller UI phát → [UIManager.cs](Assets/Script/Core/UI/UIManager.cs) xử lý tập trung |
| `GameplayScope` | [GameMessages.cs](Assets/Script/Duel/Core/GameMessages.cs) | `MatchStateChangedMessage`, `MatchCountdownChangedMessage`, `MatchTimeChangedMessage`, `MatchFinishedMessage` | [GameManager.cs](Assets/Script/Duel/Core/GameManager.cs) phát → `PauseHudButton`, `CountdownDisplayUI`, `MatchTimerDisplayUI`, `MatchEndPresentationUI` nghe |
| `LoadoutScope` | [GameMessages.cs](Assets/Script/Duel/Core/GameMessages.cs) | `BowChangedMessage`, `SkillChangedMessage`, `LoadoutChangedMessage`, `ActiveSkillSetChangedMessage`, `CardInventoryChangedMessage`, `SkinChangedMessage` | `PlayerLoadoutManager`, `CharacterSkinManager` phát → `PlayerController`, các UI kho trang bị nghe |
| `SettingsScope` | [GameMessages.cs](Assets/Script/Duel/Core/GameMessages.cs) | `AudioSettingsChangedMessage` | [SettingsModal.cs](Assets/Script/Duel/UI/SettingsModal.cs) phát → [GameManager.cs](Assets/Script/Duel/Core/GameManager.cs), [MenuMusicManager.cs](Assets/Script/Duel/UI/MenuMusicManager.cs), [StartScreen.cs](Assets/Script/Duel/UI/StartScreen.cs) cập nhật âm lượng tức thì |
| `TutorialScope` | [GameMessages.cs](Assets/Script/Duel/Core/GameMessages.cs) | `TutorialStepUpdatedMessage`, `TutorialAdvanceRequestedMessage`, `TutorialSkipRequestedMessage`, `HelpGuideContextChangedMessage` | Giao tiếp giữa `TutorialMatchController` ↔ `TutorialActivity` và `MenuScreen`/`LoadoutScreen` → `HelpGuideActivity` |

### Ví dụ luồng chạy đầy đủ của `UIScope` (Bấm nút Pause `||` → Mở & Đóng `SettingsModal`)
1. **Bước 0 — Bên nghe đăng ký từ đầu ([UIManager.cs](Assets/Script/Core/UI/UIManager.cs#L125), `#L311-L322`)**:
   - Khi game khởi tạo `UIManager`, `SubscribeEvents()` đăng ký sẵn: `WorldMessenger.Subscriber.Scope<UIScope>().Subscribe<ShowModalMessage>(HandleShowModalAsync)` và `Subscribe<HideModalMessage>(HandleHideModalAsync)` → rồi nằm chờ (`0% CPU`).
2. **Bước 1 — Người chơi bấm nút `PauseButtonHUD` ([PauseHudButton.cs](Assets/Script/Duel/UI/PauseHudButton.cs#L45-L50))**:
   - `HandlePauseClicked()` kiểm tra chưa có modal nào đang mở, rồi bắn tin qua tổng đài:
     `WorldMessenger.Publisher.Scope<UIScope>().Publish(new ShowModalMessage("UI/SettingsModal", true))`
     *(tham số `true` báo đây là mở trong trận đấu)*.
3. **Bước 2 — Tổng đài chuyển tin tới `UIManager.HandleShowModalAsync` ([UIManager.cs](Assets/Script/Core/UI/UIManager.cs#L324-L361))**:
   - Khóa `_isTransitioning = true` chống bấm đúp, kiểm tra chưa mở trùng `"UI/SettingsModal"`, rồi gọi `_modalContainer.PushAsync(options, msg.Data)` của `UnityScreenNavigator`.
   - `UnityScreenNavigator` lót `DefaultModalBackdrop.prefab` xuống dưới và lôi/tạo `SettingsModal(Clone)` vào ngăn `Modals`.
4. **Bước 3 — Vòng đời `BaseModal` & `SettingsModal` tự bật ([BaseModal.cs](Assets/Script/Core/UI/BaseModal.cs#L27-L66), [SettingsModal.cs](Assets/Script/Duel/UI/SettingsModal.cs#L88-L108))**:
   - `BaseModal.Initialize(...)` bóc `args.Span[0]` truyền vào `OnInitialize(true)` → `SettingsModal` bật nút `matchFooterGroup` (**TIẾP TỤC** / **VỀ MENU**).
   - `BaseModal.WillPushEnter(...)` gọi `OnShow()` → `SettingsModal` đóng băng trận `Time.timeScale = 0f` và nạp slider/phím từ `PlayerPrefs`.
5. **Bước 4 — Người chơi bấm Đóng `[X]` hoặc **TIẾP TỤC** ([BaseModal.cs](Assets/Script/Core/UI/BaseModal.cs#L90-L100), [SettingsModal.cs](Assets/Script/Duel/UI/SettingsModal.cs#L110-L122))**:
   - Nút gọi `CloseSelf()` → lại bắn tin ngược lên `UIScope`: `Publish(new HideModalMessage(true))`.
   - `UIManager.HandleHideModalAsync` gọi `_modalContainer.PopAsync(true)` → `BaseModal.DidPopExit` gọi `SettingsModal.OnHide()` → lưu `PlayerPrefs.Save()`, trả lại `Time.timeScale = 1f`, và cất `SettingsModal` về `[Pool] Modals`.

---

## 3. Kiến trúc Giao diện (UI) & Quy ước Prefab vs Scene

### 3.1. Bộ điều phối `UIManager`
- [UIManager.cs](Assets/Script/Core/UI/UIManager.cs) là Singleton `[DefaultExecutionOrder(-110)]` tự khởi tạo qua `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]` và sống xuyên scene (`DontDestroyOnLoad`).
- Tạo sẵn `NavigatorRootCanvas` (`ScreenSpaceOverlay`, `sortingOrder = 100`, `CanvasScaler` `1920x1080`) chứa 3 container theo thứ tự đè lớp từ `WindowContainerSettings`:
  1. `Screens` (`orderInLayer = 0`)
  2. `Modals` (`orderInLayer = 100`) — tự lót `DefaultModalBackdrop.prefab` mờ bên dưới, hỗ trợ phím `Escape` (`BackKeyMessage`).
  3. `Activities` (`orderInLayer = 200`) — lớp phủ nổi nằm trên cùng (`TutorialActivity`, `HelpGuideActivity`).
- Tự động đóng toàn bộ Modal & Activity khi scene bị unload (`HandleSceneUnloaded`) và đảm bảo luôn có `EventSystem` dùng `InputSystemUIInputModule`.

### 3.2. Quy tắc tách **Prefab** và **Scene**
- **Dạng Prefab trong `Assets/Resources/UI/` (100% UI Canvas qua `Core UIManager`)**:
  - [StartScreen.prefab](Assets/Resources/UI/StartScreen.prefab) ([StartScreen.cs](Assets/Script/Duel/UI/StartScreen.cs), `BaseScreen`) — Màn Intro 3 Video (`Video1`, `video2` loop, `video3` outro) + `Press to start` nhấp nháy + nhạc `BGM_Title` (`RawImage` + `RenderTexture` + `VideoPlayer`).
  - [MenuScreen.prefab](Assets/Resources/UI/MenuScreen.prefab) ([MenuScreen.cs](Assets/Script/Duel/UI/MenuScreen.cs), `BaseScreen`) — Toàn bộ sảnh chính (`BG`, pattern cuộn UV, bệ đứng + 5 nút skill icon, Set I–IV, hiển thị `Character` qua `RawImage` + `RenderTexture`, các nút Rank/Skin/Skill/Bow/Tutorial/PVE/PVP/Setting/`?`).
  - [LoadoutScreen.prefab](Assets/Resources/UI/LoadoutScreen.prefab) ([LoadoutScreen.cs](Assets/Script/Duel/UI/LoadoutScreen.cs), `BaseScreen`) — Toàn bộ kho Skill & Cung bằng UI Canvas chuẩn (`ScrollRect` + `GridLayoutGroup` + `RectMask2D`, `LoadedSkillPanel`, `SelectPlace`, `Stand` + `Character` `RawImage`, `SkillDetail`, `Back`, `?`). Dùng [CanvasSkillCardSlot.cs](Assets/Script/Duel/UI/CanvasSkillCardSlot.cs) và [CanvasSetOptionBar.cs](Assets/Script/Duel/UI/CanvasSetOptionBar.cs).
  - [BattleHudScreen.prefab](Assets/Resources/UI/BattleHudScreen.prefab) ([BattleHudScreen.cs](Assets/Script/Duel/UI/BattleHudScreen.cs), `BaseScreen`) — Toàn bộ HUD trận đấu (`PlayerHealthBar`, `EnemyHealthBar`, `MoveButton`, `Skill Bar`, `MatchTimerDigitsContainer`, `CountdownDisplayImage`, `PauseButtonHUD`, `MatchEndResultUI`) dùng chung cho cả Map 1 & Map 2 qua `ShowScreenMessage`.
  - [SettingsModal.prefab](Assets/Resources/UI/SettingsModal.prefab) — Cửa sổ cài đặt nhiều tab (`Audio`, `Controls`), thanh trượt, nút `Tiếp tục` / `Về Menu`.
  - [TutorialActivity.prefab](Assets/Resources/UI/TutorialActivity.prefab) — Khung hướng dẫn thực hành 4 bước trong trận + màn tối spotlight 4 mảnh + icon ngón tay.
  - [HelpGuideActivity.prefab](Assets/Resources/UI/HelpGuideActivity.prefab) — Thẻ hướng dẫn gọn + icon ngón tay xoay 4 hướng cho `Menu` / `Skill` / `Bow`.
  - [DefaultModalBackdrop.prefab](Assets/Resources/DefaultModalBackdrop.prefab) — Nền tối mờ mặc định cho Modal.
- **Prefab Sân khấu & Arena trong `Assets/Resources/Gameplay/`**:
  - [LobbyCharacterStage.prefab](Assets/Resources/Gameplay/LobbyCharacterStage.prefab) ([LobbyCharacterStage.cs](Assets/Script/Duel/UI/LobbyCharacterStage.cs)) — Sân khấu tách biệt đặt ở `(120, 0, 0)` quay riêng con `Character` đổ vào `RenderTexture` cho `MenuScreen` / `LoadoutScreen`, tự tắt khi vào trận.
  - [Arena_Map1.prefab](Assets/Resources/Gameplay/Arena_Map1.prefab) và [Arena_Map2.prefab](Assets/Resources/Gameplay/Arena_Map2.prefab) — Đóng gói sẵn địa hình, spawn points, 2 nhân vật và `GameManager`, được `StageController` sinh/hủy động trực tiếp trong `Main.unity`.
- **Scene duy nhất [Main.unity](Assets/Scenes/Main.unity)** (`EditorBuildSettings.asset` chỉ build đúng 1 Scene này):
  - Chỉ gồm 3 đối tượng gốc: `Main Camera`, `Global Light 2D`, và `StageController` ([StageController.cs](Assets/Script/Duel/Core/StageController.cs)) điều phối chuyển qua lại `StartScreen` → `MenuScreen` / `LoadoutScreen` → `Arena_Map1` / `Arena_Map2` ngay trong 1 Scene (`0` lần gọi `SceneManager.LoadScene` khi chơi). Toàn bộ `.prefab` UI đã được đóng gói sẵn để chỉnh tay trực tiếp trong Editor (không còn Editor auto-builder ghi đè).

### 3.3. Phân biệt `SpriteRenderer` vs `Canvas` & 3 chế độ Render Mode (`Overlay`, `Camera`, `World`)

| Khái niệm / Chế độ | Bản chất hoạt động | Đè lớp (Layering) | Khi nào dùng? |
|---|---|---|---|
| **`SpriteRenderer` + `Collider2D`** *(Thế giới 2D)* | Vật thể ngoài thế giới game (tọa độ mét world). Không có `CanvasScaler`/`ScrollRect`/`Mask` tự co giãn theo tỉ lệ màn hình. | Chỉnh tự do từng vật bằng `Sorting Layer` + `Order in Layer`. | Nhân vật, mũi tên, quái, đất đá, nền bản đồ, hiệu ứng VFX trong map. |
| **`Canvas - Screen Space Overlay`** *(mặc định của `NavigatorRootCanvas`)* | Dán phẳng trực tiếp lên mặt kính màn hình theo tỉ lệ `CanvasScaler`, **không phụ thuộc Camera**. | **Luôn nằm trên cùng** tất cả `SpriteRenderer`/3D trong Scene (`Screens = 0`, `Modals = 100`, `Activities = 200`). | HUD trận đấu, mọi Popup (`SettingsModal`), `TutorialActivity`, `HelpGuideActivity`, Loading Screen. |
| **`Canvas - Screen Space Camera`** | Vẫn co giãn vừa màn hình nhưng neo trước 1 `Camera` ở khoảng Z `Plane Distance`. | Dùng chung `Order in Layer` với vật thể 2D/3D (kẹp được nhân vật vào giữa 2 lớp, nhưng cả `Screen` dùng chung 1 `Order` → dễ đụng với nền/đạn/khói và cần chỉnh camera khi chiếu tọa độ `TutorialActivity`). | Khi bắt buộc phải để nhân vật/Particle 3D thật chui xuyên qua giữa UI và nền. |
| **`Canvas - World Space`** | Biến Canvas thành 1 tấm bảng vật lý trong không gian thế giới game `(x, y, z)`. | Xa/gần, nghiêng, to/nhỏ theo góc nhìn của Camera. | Thanh máu trên đầu nhân vật/quái, số damage nhảy lên, tên nhân vật, bảng hiệu trong map 3D. |

#### Giải pháp **`RenderTexture` + `RawImage`** (khi đưa `Menu` / `Loadout` có nhân vật vào UI Canvas `Overlay`)
- **Vấn đề gặp phải nếu chỉ đổi sang `Canvas`**: Nếu dùng `Overlay`, nền `BG` của `MenuScreen`/`LoadoutScreen` sẽ che mất con `Character` (`SpriteRenderer`) đứng ngoài Scene. Còn nếu đổi `NavigatorRootCanvas` sang `Screen Space Camera`, cả 1 Prefab `MenuScreen` chỉ có đúng **1 số `Order in Layer` duy nhất** (đẩy cao hơn `Character` `0..5` thì nền `BG` che mất nhân vật; để thấp hơn thì nhân vật đè lên chữ/bệ; ngoài ra trong trận mũi tên/khói `Order 0..5` có thể đè thanh máu `Order 0` và `TutorialActivity.cs` phải viết lại phép chiếu tọa độ đang mặc định camera = `null`).
- **Cách hoạt động của `RenderTexture` + `RawImage`**:
  1. Đặt cụm nhân vật `Character` (+ `Stand` / `Gear` / `Animator`) ở một góc riêng ngoài vùng nhìn Camera chính, kèm **1 Camera phụ nhỏ** đặt `Clear Flags = Solid Color (Alpha = 0)` chỉ quay đúng Layer nhân vật đó.
  2. Camera phụ xuất hình ảnh trực tiếp vào một tấm ảnh động **`RenderTexture`**.
  3. Trên `MenuScreen.prefab` và `LoadoutScreen.prefab`, đặt 1 ô **`RawImage`** trỏ tới `RenderTexture` đó ngay giữa màn hình.
- **Kết quả**: `RawImage` sắp xếp thứ tự trên-dưới ngay trong Hierarchy của chính Prefab (`BG` dưới → `Stand` + `RawImage` giữa → nút/chữ trên), nhân vật đổi Cung/Skin/Animation vẫn chạy mượt, còn `NavigatorRootCanvas` giữ nguyên `Screen Space Overlay` an toàn 100%.

---

## 4. Pool & Tài nguyên (`PoolManager` & `AssetLoader`)

- [AssetLoader.cs](Assets/Script/Core/Assets/AssetLoader.cs): Đọc asset từ `Resources/` và cache vào dictionary RAM theo key `"{Type}:{key}"`.
- [PoolManager.cs](Assets/Script/Core/Pool/PoolManager.cs) (`[DefaultExecutionOrder(-120)]`, `DontDestroyOnLoad`):
  - `Prewarm(prefab, count)`: Sinh trước instance tắt sẵn (ví dụ `GameManager.Start()` gọi `PlayerController.PrewarmDefaultArrow(12)`).
  - `Rent(...)` / `Return(...)`: Mượn/trả object về `GameObjectPool`; nếu object nằm ngoài pool sẽ hủy fallback an toàn.
  - Tự trả/dọn dữ liệu pool theo `SceneManager.sceneUnloaded`, qua `CleanupAfterArenaUnload()` do [StageController.cs](Assets/Script/Duel/Core/StageController.cs) gọi mỗi lần thoát trận trong `Main.unity`, và trước mỗi trận mới (`StartMatch`).

---

## 5. Luồng Scene, Dữ liệu xuyên Scene & Hệ thống Chiến đấu

### 5.1. Dữ liệu bền vững & Luồng 1-Scene (`Main.unity` + `StageController`)
- `GameModeManager`: Lưu chế độ chơi (`PVE`, `PVP`, `Tutorial`) và chế độ đồ P2 (`Random`, `UseSet2`, `Mirror`) trong `PlayerPrefs`.
- `PlayerLoadoutManager`: Lưu Cung, 5 chiêu thức, và **4 bộ Set kỹ năng (I–IV)** trong `PlayerPrefs`; đọc danh sách gốc từ `Resources/LoadoutDatabase`.
- `CharacterSkinManager`: Lưu & áp skin nhân vật (`CharacterSkinDatabase`).
- `KeybindingManager`: Lưu cấu hình phím di chuyển & 5 ô kỹ năng cho P1 và P2.
- **Kiến trúc 1-Scene duy nhất (`Main.unity` + `StageController` + 100% Core UI Prefab)**:
  - Khi bấm Play tại [Main.unity](Assets/Scenes/Main.unity), `StageController` ([StageController.cs](Assets/Script/Duel/Core/StageController.cs)) mở `StartScreen` ([StartScreen.cs](Assets/Script/Duel/UI/StartScreen.cs)) từ `Assets/Resources/UI/StartScreen.prefab` chạy 3 clip Intro (`Video1`, `video2` loop, `video3` outro).
  - Hết Intro, `StageController.OpenMenuFromStart()` bật `LobbyCharacterStage` (cụm nhân vật + `PreviewCamera` `RenderTexture`), phát nhạc Lobby qua `MenuMusicManager`, và mở `MenuScreen` trong ngăn `Screens` của `UIManager`.
  - Chuyển `MenuScreen` ↔ `LoadoutScreen` hoặc bấm vào trận `EnterMatch(...)` (`Arena_Map1` / `Arena_Map2`), đấu lại `ReloadCurrentArena()`, hoặc `ReturnToMenu()` đều diễn ra ngay trong `Main.unity` qua `StageController` + `UIManager` + `PoolManager.CleanupAfterArenaUnload()`, hoàn toàn không gọi `SceneManager.LoadScene`.
  - [ButtonAudioManager.cs](Assets/Script/Duel/Audio/ButtonAudioManager.cs) quét button khi `sceneLoaded` và bắt UI động khi click qua `EventSystem.RaycastAll`.
  - [CanvasSkillCardSlot.cs](Assets/Script/Duel/UI/CanvasSkillCardSlot.cs) và [CanvasSetOptionBar.cs](Assets/Script/Duel/UI/CanvasSetOptionBar.cs) thay thế hoàn toàn 12 script UI `SpriteRenderer` cũ (`MenuController`, `LoadoutSceneController`, `SkillCardSlotUI`..., đã xóa sạch khỏi dự án).

#### Vị trí các Manager khi bấm Play trong Unity
| Loại trong bộ nhớ | Tên cụ thể | Thấy ở đâu khi game chạy? | File |
|---|---|---|---|
| **GameObject sống dưới `DontDestroyOnLoad`** | `[Core] PoolManager` | Hierarchy → mục `DontDestroyOnLoad` (chứa các `Pool_<Prefab>`) | [PoolManager.cs](Assets/Script/Core/Pool/PoolManager.cs) |
| **GameObject sống dưới `DontDestroyOnLoad`** | `[Core] UIManager` | Hierarchy → `DontDestroyOnLoad` (tự sinh sau Scene load, chứa `NavigatorRootCanvas`) | [UIManager.cs](Assets/Script/Core/UI/UIManager.cs) |
| **GameObject sống dưới `DontDestroyOnLoad`** | `ButtonAudioManager` | Hierarchy → `DontDestroyOnLoad` (tự sinh trước Scene đầu) | [ButtonAudioManager.cs](Assets/Script/Duel/Audio/ButtonAudioManager.cs) |
| **GameObject sống dưới `DontDestroyOnLoad`** | `SkillAudioManager` | Tự khởi tạo lười (`Instance`) **chỉ khi vào trận** và phát SFX chiến đấu đầu tiên | [SkillAudioManager.cs](Assets/Script/Duel/Audio/SkillAudioManager.cs) |
| **GameObject sống dưới `DontDestroyOnLoad`** | `MenuMusicManager` | Hierarchy → `DontDestroyOnLoad` (sinh từ Menu) | [MenuMusicManager.cs](Assets/Script/Duel/UI/MenuMusicManager.cs) |
| **GameObject sống dưới `DontDestroyOnLoad`** | `PlayerLoadoutManager`, `PlayerCardInventory` (`PlayerSkillInventory`), `CharacterSkinManager` | Hierarchy → `DontDestroyOnLoad` (sinh khi Menu/Loadout truy cập `.Instance` lần đầu, giữ đồ P1 sang `Map1`/`Map2`) | [PlayerLoadoutManager.cs](Assets/Script/Duel/Data/PlayerLoadoutManager.cs), [PlayerSkillInventory.cs](Assets/Script/Duel/Data/PlayerSkillInventory.cs), [CharacterSkinManager.cs](Assets/Script/Duel/Data/CharacterSkinManager.cs) |
| **Static Class (chỉ nằm trong RAM C#)** | `GameModeManager`, `KeybindingManager`, `WorldMessenger`, `AssetLoader` | **Không có GameObject trong Hierarchy**; đọc/ghi trực tiếp `PlayerPrefs` hoặc biến `static` trong RAM | [GameModeManager.cs](Assets/Script/Duel/Core/GameModeManager.cs), [KeybindingManager.cs](Assets/Script/Duel/Input/KeybindingManager.cs), [WorldMessenger.cs](Assets/Script/Core/PubSub/WorldMessenger.cs), [AssetLoader.cs](Assets/Script/Core/Assets/AssetLoader.cs) |
| **Component gắn trong Scene `Main.unity` / Arena Prefab** | `StageController`, `GameManager` | `StageController` gắn cố định trong `Main.unity`; `GameManager` nằm trong `Arena_Map1`/`Arena_Map2` Prefab (sinh ra khi vào trận, hủy khi về Menu) | [StageController.cs](Assets/Script/Duel/Core/StageController.cs), [GameManager.cs](Assets/Script/Duel/Core/GameManager.cs) |

### 5.2. Khởi tạo trận đấu trong `GameManager`
Khi [StageController.cs](Assets/Script/Duel/Core/StageController.cs) sinh [Arena_Map1.prefab](Assets/Resources/Gameplay/Arena_Map1.prefab) hoặc [Arena_Map2.prefab](Assets/Resources/Gameplay/Arena_Map2.prefab) ngay trong `Main.unity`, `GameManager` ([GameManager.cs](Assets/Script/Duel/Core/GameManager.cs)) chạy tuần tự:
1. Gắn các UI hiển thị nếu thiếu (`CountdownDisplayUI`, `MatchTimerDisplayUI`, `MatchEndPresentationUI`) và mở [BattleHudScreen.prefab](Assets/Resources/UI/BattleHudScreen.prefab) qua `UIManager` (`ShowScreenMessage`).
2. `StartMatch()`:
   - Xóa tên cũ, trả toàn bộ object về `PoolManager`.
   - `ConfigureParticipants()`: Bind `HealthUI`, áp Cung/Skill/Skin của P1 từ `PlayerLoadoutManager`/`CharacterSkinManager`, cấu hình P2 theo `GameModeManager` (`PVP` bật `KeyInput` P2; `Tutorial` tắt AI & tạo `TutorialMatchController`; `PVE` random Skin/Cung/5 Skill theo độ hiếm cho Bot).
   - `ConfigureHUD(isPvp)`: Tìm `MoveButton` và `Skill Bar` bên trong `BattleHudScreen` (đang active trên `UIManager`); nếu `PVP` thì ẩn `MoveButton` và nhân bản đối xứng `Skill Bar P2`.
   - `PlaceAtSpawn(...)`: Đặt `playerOne` về `playerSpawn` (`P_spawn ` tại `(-5, -2.25, 0)`) và `playerTwo` về `enemySpawn` (`E_spawn` tại `(5, -2.25, 0)`), đồng bộ `Rigidbody2D` và quay mặt nhìn nhau.
   - Đếm ngược `countdownDuration = 4f` → chuyển `GameState.Playing` → đếm giờ `matchDuration = 90f` (riêng `Tutorial` bỏ qua đếm ngược và timer).

### 5.3. Kiến trúc Nhân vật (`PlayerController`)
Mỗi nhân vật được chia module thành các component bắt buộc gắn chung trên GameObject ([PlayerController.cs](Assets/Script/Duel/Characters/PlayerController.cs)):
- `PlayerStats`: Máu, hồi máu, trạng thái sống/chết và hiệu ứng khống chế (`Stun`, `Silence`, `Freeze`, `Burn`, `Poison`, `Slow`...).
- `Gear`: Trang bị Cung (`BowData`) và áp nội tại cung (`BowPassive`).
- `PlayerMove`: Di chuyển ngang và né/lướt (`Rigidbody2D`).
- `PlayerAction`: Thi triển 5 kỹ năng, quản lý cooldown từng ô và trạng thái hành động (`ActionState`).
- `AutoShoot`: Tự động bắn tên khi nhân vật đứng yên và đủ điều kiện tấn công.
- `PlayerAnim` + `AnimEvent`: Điều khiển Animator và đồng bộ frame tung chiêu/bắn tên.
- `InputSource`: Lớp trừu tượng cho đầu vào từ bàn phím (`KeyInput`), nút cảm ứng (`TouchInput` + `MobileButton`), hoặc AI (`Bot`).

---

## 6. Hệ thống Hướng dẫn (Tutorial & Help Guide)

### 6.1. Hướng dẫn 4 bước trong trận (`TutorialMatchController` + `TutorialActivity`)
- **Kịch bản & Điều kiện chuyển bước** ([TutorialMatchController.cs](Assets/Script/Duel/Core/TutorialMatchController.cs)):
  - **Bước 1 (Di chuyển & Tự bắn)**: Đóng băng (`Time.timeScale = 0`) đợi người chơi nhấn giữ Di chuyển (`Left/Right` hoặc phím P1), thả băng cho chạy đủ `0.45s` rồi tự sang bước 2.
  - **Bước 2 (5 Kỹ năng)**: Reset cooldown cả 5 ô về `0s`, đóng băng đợi người chơi bấm 1 ô Skill hợp lệ, chạy demo kỹ năng rồi tự sang bước 3.
  - **Bước 3 (Né mũi tên)**: Địch bắn tên thật bay tới gần (`42%` quãng đường) thì đóng băng nếu người chơi chưa né; người chơi bấm di chuyển né trúng là sang bước 4.
  - **Bước 4 (HUD Máu, Đồng hồ & Pause)**: Đóng băng giới thiệu thanh máu 2 bên, đồng hồ `90s` và nút `||`, có nút **VÀO TRẬN PVE** để bắt đầu chơi thật.
- **Hiển thị Spotlight & Ngón tay** ([TutorialActivity.cs](Assets/Script/Duel/UI/TutorialActivity.cs)):
  - Mở bằng `playAnimation: false` để tránh sai tọa độ do hiệu ứng phóng scale `0.3` mặc định của `ActivityEnterAnimation`.
  - Màn tối 4 mảnh `SpotlightScrim` (`DimTop`, `DimBottom`, `DimLeft`, `DimRight`) tự tính toán bằng cách chiếu góc thế giới (`GetWorldCorners`) của `MoveButton`, `Skill Bar`, hoặc dải HUD trên cùng vào không gian `spaceRect = _selfRect.parent`, chừa đúng vùng sáng rỗng để vừa làm sáng nút vừa cho click xuyên qua trực tiếp.
  - `HighlightFrame` vẽ 4 cạnh viền vàng nhấp nháy xung quanh vùng sáng; icon [TutorialFingerPointer.png](Assets/Resources/UI/TutorialFingerPointer.png) đặt sát mép nút và nhún qua `AnimatePointer(...)` trong `Update()`.

### 6.2. Hướng dẫn tương tác ngoài trận (`HelpGuideActivity`)
- Gồm 3 bộ hướng dẫn ngắn gọn trong [HelpGuideActivity.cs](Assets/Script/Duel/UI/HelpGuideActivity.cs): `MenuSteps` (4 bước), `SkillSteps` (4 bước), `BowSteps` (3 bước).
- Nghe `HelpGuideContextChangedMessage` để tự đổi bộ hướng dẫn khi người chơi bấm qua lại giữa tab `Skill` và `Bow` trong `Loadout`.
- Xoay ngón tay `TutorialFingerPointer` theo 4 hướng (`Up`, `Down`, `Left`, `Right`) qua `ApplyFingerOrientation(...)` và nhún theo trục chỉ trong `Update()`.

---

### 6.3. Animation con trỏ & viền sáng bằng Code (thay cho Unity Animator)
Toàn bộ chuyển động của ngón tay hướng dẫn, khung thẻ và viền sáng được chạy bằng toán học trong `Update()` thay vì clip Animation của Unity:
- **Lý do dùng `Time.unscaledTime` / `Time.unscaledDeltaTime`**: Khi Tutorial đóng băng trận (`Time.timeScale = 0`), mọi `Time.deltaTime` và `Animator` chế độ `Normal` đều bị đứng im. Dùng `unscaledTime` giúp ngón tay vẫn nhún và viền vẫn nhấp nháy ngay cả lúc game đang tạm dừng chờ người chơi bấm nút.
- **Nhịp nhún ngón tay (`TutorialActivity.AnimatePointer`, `HelpGuideActivity.Update`)**:
  - `float bob = Mathf.Sin(Time.unscaledTime * 6f) * 10f;` tạo dao động sóng sin từ `-10px` đến `+10px` (tần số ~1 nhịp/giây), cộng vào `_moveBasePos` hoặc `_pointerBasePos + _bobDirection * bob`.
- **Viền sáng nhấp nháy (`TutorialActivity.Update`)**:
  - `float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);` quy đổi sin `[-1..1]` về `[0..1]`, rồi `Color.Lerp(vàng cam, vàng sáng, pulse)` lên 4 cạnh `highlightFrameEdges`.
- **Trượt khung `CardPanel` mượt**:
  - `Vector2.Lerp(current, target, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime))` tạo chuyển động giảm tốc mượt không phụ thuộc FPS.
- *(Ghi chú: Nếu sau này muốn tự làm Animation bằng tay trong Unity Animator, chỉ cần gắn `Animator` có **`Update Mode = Unscaled Time`** lên object con `FingerIcon` bên trong `MovePointer`/`PointerBadge` để Animator điều khiển offset/scale cục bộ, còn vị trí cha vẫn để code tự căn theo từng độ phân giải màn hình.)*

---

## 7. Tổng hợp các câu hỏi & quyết định thiết kế từ lịch sử dự án (`2026-11-30` → `2026-12-08`)

1. **PubSub (`ZBase.Foundation.PubSub`) hoạt động thế nào, có quét `Update()` không & hơn gì C# event?**
   - Không hề quét `Update()`: bên nghe nộp hàm vào Dictionary theo kiểu tin nhắn và `Scope`, bên phát gọi `Publish(struct)` thì tổng đài gọi thẳng tới hàm đang chờ (`0% CPU` lúc rảnh).
   - Ưu thế so với C# event/Singleton: chia kênh `Scope` rõ ràng (`UIScope`, `GameplayScope`, `LoadoutScope`, `SettingsScope`, `TutorialScope`), gói tin là `readonly struct : IMessage` nên ít rác GC, hỗ trợ `await PublishAsync`, và an toàn khi `Dispose()` ngay giữa lúc đang phát tin.
2. **Vì sao `AOGremake` dùng `Resources.Load` qua `AssetLoader` thay vì Addressables như dự án cũ?**
   - Game quy mô gọn nhẹ, không tải asset từ server từ xa nên dùng `Resources/` tránh cấu hình build Addressables phức tạp, vẫn giữ chung interface `AssetLoader.Load<T>` / `PoolManager.Rent(key)` để dễ nâng cấp về sau.
3. **1 `PoolManager` nhưng bên trong có nhiều pool con không & có bị `dirty state`?**
   - Chỉ gọi 1 cổng `PoolManager.Instance.Rent(...)` / `Return(...)`; bên trong `PoolManager` tự quản lý `Dictionary<GameObject, GameObjectPool>` theo từng loại prefab. Trạng thái cũ (`dirty state`) được tránh bằng cách reset sạch biến trong `Arrow.ResetState()` và `PlayerController.ResetPlayer()`.
4. **Tại sao dùng `SettingsModal.prefab`, `TutorialActivity.prefab`, `HelpGuideActivity.prefab`, `DefaultModalBackdrop.prefab` và gom toàn bộ màn hình sang UI Prefab (`StartScreen`, `MenuScreen`, `LoadoutScreen`, `BattleHudScreen`)?**
   - `UnityScreenNavigator` quản lý các `Screen`, `Modal` và `Activity` dưới dạng Prefab trong `Assets/Resources/UI/` để tự động xếp lớp (`Screens = 0` → `Modals = 100` → `Activities = 200`), cất giữ tái sử dụng qua `[Pool]` và không cần tải lại Scene khi chuyển màn.
   - *(Lịch sử: Trước Đợt 7–9, các nút đơn lẻ như `PauseButtonHUD`/`HelpButton` và cả sảnh `Menu`/`Loadout` từng đặt trực tiếp bằng `SpriteRenderer` trong các Scene cũ; nay tất cả đã chuyển 100% thành UI Canvas Prefab và các Scene/script cũ đã được xóa.)*
5. **Các thông số ban đầu khi vào trận trong `GameManager` lấy ở đâu?**
   - Tọa độ bắt đầu (`P_spawn ` `(-5, -2.25, 0)`, `E_spawn` `(5, -2.25, 0)`), `playerOne`, `playerTwo`, `HealthUI`, `Rules` (`countdownDuration = 4f`, `matchDuration = 90f`) lấy từ Scene Inspector; chế độ chơi từ `GameModeManager`; Cung/Skill/Skin P1 từ `PlayerLoadoutManager`/`CharacterSkinManager`; trang bị Bot từ `LoadoutDatabase`/`CharacterSkinDatabase`.
6. **Vì sao từng gặp lỗi trùng 2 đồng hồ / 2 countdown, lệch con trỏ Tutorial, ngược hướng kéo cuộn & hitbox slot rộng hơn thẻ?**
   - Trùng đồng hồ/countdown: do giữ cả script `GameUI` cũ lẫn `CountdownDisplayUI`/`MatchTimerDisplayUI` mới → đã dọn gọn.
   - Lệch con trỏ & vùng sáng lúc mới vào Tutorial: do `playAnimation: true` phóng từ `scale = 0.3` lên `1.0` ở frame 0 làm sai phép chiếu tọa độ → đã chuyển `playAnimation: false`, chiếu theo `spaceRect = _selfRect.parent` và refresh khi `IsTransitioning`.
   - Cuộn danh sách trong Loadout: chỉnh `invertDrag` đúng chiều kéo tay và bỏ điều kiện ngắt `isDragging` khi con trỏ trượt ra ngoài viền `BG` lúc chưa nhả chuột.
   - Vùng bấm slot to hơn thẻ thật: do `SkillCardSlotUI.ContainsPoint` cũ tự nhân `0.62 x 0.92` lớn hơn kích thước thẻ `0.90 x 1.62` → đã sửa bám sát `baseRenderer.bounds`.
7. **`static class` có gắn vào GameObject được không, khi nào nên dùng `static` vs `MonoBehaviour` hiện trong Hierarchy?**
   - Class `static` không kế thừa `MonoBehaviour` nên không gắn được lên GameObject và cũng không hiện trường `static` trên Inspector.
   - Dùng **`static`** cho logic thuần / đọc-ghi `PlayerPrefs` / tổng đài / cache không cần `Update`, `Coroutine`, `AudioSource` hay kéo thả Inspector (`GameModeManager`, `KeybindingManager`, `WorldMessenger`, `AssetLoader`).
   - Dùng **`MonoBehaviour`** (kèm `DontDestroyOnLoad` nếu cần sống xuyên scene) khi cần **kéo thả/chỉnh thông số Inspector**, chạy **`Update`/`Coroutine`**, gắn component Unity (`AudioSource`, `Canvas`, `Transform` cha chứa pool như `PoolManager`, `UIManager`), hoặc quan sát debug trực tiếp trong Hierarchy khi Play.
8. **`static class` có tồn tại mãi & tự chạy không? Tại sao `SkillAudioManager` lại có mặt từ `Menu`, có nên gộp `PlayerLoadoutManager` + `PlayerSkillInventory`, và tại sao `[Core] UIManager` ban đầu chỉ toàn vỏ rỗng?**
   - `static class` sống suốt vòng đời `AppDomain`, khởi tạo lười khi được gọi tới lần đầu, không tự chạy `Update()` (`0% CPU`), nhưng nếu tắt **Domain Reload** trong Unity Editor thì biến `static` trong RAM cần `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` để reset khi bấm Play lại.
   - `SkillAudioManager` và `ButtonAudioManager` đều dùng `[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]` nên xuất hiện sẵn dưới `DontDestroyOnLoad` từ đầu; ở `Menu` skill không kêu, `SkillAudioManager` chỉ chờ sẵn cho 13 SFX bắn tên/kỹ năng trong trận (`Map1`/`Map2`).
   - Nên **giữ tách riêng** `PlayerLoadoutManager` (đồ đang đeo & 4 Set) với `PlayerSkillInventory` (kho thẻ & nâng cấp Level 1..10) cho sạch trách nhiệm.
   - `[Core] UIManager` chỉ hiện 6 vỏ rỗng (`Screens`, `Modals`, `Activities` và 3 `[Pool]`) lúc chưa mở popup vì UI chỉ được `Instantiate` vào `Modals`/`Activities` khi bật (`SettingsModal`, `HelpGuideActivity`, `TutorialActivity`) và cất vào `[Pool]` khi đóng lại.
9. **`Assets/Prefab/` vs `AssetLoader` (`Resources/`), `SkillAudioManager` nên chỉ có khi vào trận, và nhạc nền trận đấu do ai chạy?**
   - **Prefab trong `Assets/Prefab/`**: Không cần chuyển toàn bộ sang `Resources/`. `PoolManager.Rent(GameObject prefab, ...)` nhận trực tiếp `GameObject` kéo thả trên Inspector/ScriptableObject (`Bomb.prefab`, `Trap.prefab`, `BloodParticles.prefab`...); `AssetLoader` (`Resources.Load`) chỉ dùng cho asset cần gọi bằng chuỗi tên (`LoadoutDatabase`, `HighBeamEffect`, `Smoke*`, UI Prefabs). *(Lưu ý: `arrow.prefab` vẫn đang ở `Assets/Prefab/`, nên nhánh `AssetLoader.LoadPrefab("arrow")` là dự phòng Editor — khi build bản thật cần đặt vào `Resources/` hoặc gán sẵn vào `BowData`/`PlayerController`.)*
   - **`SkillAudioManager`**: Đã bỏ `BeforeSceneLoad`, chuyển sang khởi tạo lười khi vào trận chiến để không chiếm chỗ/nạp clip ở `Start`/`Menu`/`Loadout`.
   - **Nhạc nền trận đấu**: Do [GameManager.cs](Assets/Script/Duel/Core/GameManager.cs) chạy trên `bgmSource` (`SetupAudio()` → dừng `MenuMusicManager`, gọi `PlayMatchBgm()` phát `map1Bgm` / `map2Bgm` theo scene và nhân `BGM_Volume`). Đã nối lại `SetupAudio()` vào `GameManager.Start()`.
10. **Vì sao `UIManager` chia mỗi loại thành 2 (`Screens` + `[Pool] Screens`, `Modals` + `[Pool] Modals`, `Activities` + `[Pool] Activities`), và `[RuntimeInitializeOnLoadMethod]` được quy định ở đâu?**
    - **Chia 2 cho mỗi tầng UI**: Đây là cơ chế pool có sẵn của `ZBase.UnityScreenNavigator` (`_enablePooling: 1` trong `UnityScreenNavigatorSettings.asset`). Ngăn chính (`Screens` / `Modals` / `Activities`) chứa UI **đang hiện trên màn hình** (như `TutorialActivity(Clone)` dưới `Activities`), còn ngăn `[Pool] ...` làm **kho cất tạm khi đóng** (tắt ẩn đi thay vì `Destroy`, lần sau mở lại móc ra dùng ngay).
    - **Quy định `[RuntimeInitializeOnLoadMethod]`**: Là Attribute chuẩn của Unity đặt trực tiếp trên hàm `static` trong chính file cần khởi tạo (không nằm tập trung trong 1 file cấu hình riêng). Thứ tự mốc chạy khi bấm Play: `SubsystemRegistration` (reset `static` ở `WorldMessenger`, `LoadoutScreen`) → `BeforeSceneLoad` (`ButtonAudioManager`, `SettingsModal.ApplySavedSettingsOnBoot`) → nạp Scene `Main.unity` + `Awake()` (theo `[DefaultExecutionOrder]`) → `AfterSceneLoad` (`UIManager`). Những hệ thống theo màn/nhu cầu (`SkillAudioManager`, `PlayerLoadoutManager`, `PoolManager`) không gắn tag này mà khởi tạo lười qua `.Instance`.
11. **`DefaultModalBackdrop` là gì, `Instance` hoạt động ra sao, và bản chất việc gán `=` trong Unity C#?**
    - **`DefaultModalBackdrop`**: Là tấm nền đen mờ (`alpha = 0.75f`, `raycastTarget = true`) gắn component `ModalBackdrop`, được `UnityScreenNavigator` tự chèn ngay dưới `SettingsModal` để làm tối cảnh sau, chặn click xuyên xuống dưới, và tự đóng Modal khi bấm ra vùng tối (`_closeModalWhenClicked = true`).
    - **`Instance` (Singleton Pattern)**: Là cổng truy cập tĩnh giữ đúng **1 bản thể duy nhất** trong RAM. Lần đầu gọi `.Instance`: nếu chưa có thì tìm trong Scene hoặc tự `new GameObject` + `DontDestroyOnLoad`; nếu có lỡ dư bản thứ 2 trong `Awake()` thì cái sau tự `Destroy(gameObject)`. `HasInstance` dùng để kiểm tra có tồn tại chưa mà không tự tạo mới.
    - **Phép gán `=` & kéo thả Inspector trong Unity**: Biến kiểu class/Component (`Button`, `Image`, `Transform`, `GameObject`) là **tham chiếu (con trỏ tới địa chỉ object thật)**, không phải tạo bản sao. Kéo thả ở Inspector, gọi `GetComponent<T>()`, hay `a = b` đều là **nối dây tham chiếu** tới đúng component thật để chỉnh sửa trực tiếp thuộc tính của nó.
12. **Dự án cũ (`Eatventure`) dùng những Scene gì, và khi nào thì thực sự cần tách Scene mới?**
    - **Dự án `Eatventure`**: Chỉ có **1 Scene chính duy nhất** trong `EditorBuildSettings.asset` là `a__main-scene.unity` (nạp thêm `b__debug-scene.unity` dạng `LoadSceneMode.Additive` qua Addressables khi bật debug); toàn bộ màn chơi, map, shop, UI đều chạy trong 1 scene đó bằng Prefab/Addressables + `UIManager`. *(Các scene `a__main-scene_xep_map`, `c__asset_map_1`, `test_view*`... chỉ là scene editor/test nội bộ của dev, không nằm trong bản build.)*
    - **Khi nào mới nên tách Scene riêng**: Khi 2 nơi có **Lighting/NavMesh/Physics 2D-3D/Skybox/RenderSettings hoàn toàn khác nhau**, dung lượng môi trường map quá lớn cần giải phóng RAM hẳn khi đổi màn (`Menu` ↔ `Map1`/`Map2`), hoặc cần tách Scene test riêng trong Editor (`Map1`, `Map2`). Còn **tất cả các màn UI / tab / kho đồ / chọn tướng / shop** có chung nền và camera thì **gộp làm Prefab UI hoặc `GameObject.SetActive` trong 1 Scene** để chuyển tức thì `0ms`.
13. **Kiến trúc đích hiện tại (`Main.unity` 1-Scene) vận hành như thế nào và có còn cần Editor Prefab Auto-Builder không?**
    - Dự án hiện chỉ còn **duy nhất `Assets/Scenes/Main.unity`** trong cả ổ đĩa lẫn `EditorBuildSettings.asset`. [StageController.cs](Assets/Script/Duel/Core/StageController.cs) làm nhạc trưởng bật `StartScreen` → `MenuScreen` / `LoadoutScreen` ↔ `Arena_Map1` / `Arena_Map2` Prefab hoàn toàn không gọi `SceneManager.LoadScene`.
    - Các Editor Prefab Auto-Builder (`MenuLoadoutPrefabBuilder`, `SettingsModalPrefabBuilder`, `StartScreenMainBuilder`) đã được gỡ bỏ sau khi tạo xong `.prefab` để từ nay bạn có thể chỉnh tay bố cục/kích thước/sprite trực tiếp trên từng `.prefab` trong `Assets/Resources/UI/` mà không lo script `[InitializeOnLoad]` ghi đè ngược lại.

---

## 8. Lịch sử cập nhật (Changelog)

- **2026-12-08 (Đợt 10 — Dọn dẹp triệt để Scene & Script thừa)**:
  - Xóa hoàn toàn 4 scene cũ (`Start.unity`, `Menu.unity`, `Map1.unity`, `Map2.unity`), chỉ giữ lại duy nhất [Main.unity](Assets/Scenes/Main.unity).
  - Xóa 4 script UI thừa cũ (`MenuLobbyBoot.cs`, `SettingsPopupUI.cs`, `SpriteButton2D.cs`, `WorldButtonLabel.cs`) và 3 Editor Prefab Auto-Builder dùng một lần (`MenuLoadoutPrefabBuilder.cs`, `SettingsModalPrefabBuilder.cs`, `StartScreenMainBuilder.cs`) để tránh ghi đè chỉnh tay Prefab trên máy khác.
  - Gỡ bỏ các nhánh fallback `SceneManager.LoadScene("Menu")` tại [MenuScreen.cs](Assets/Script/Duel/UI/MenuScreen.cs), [SettingsModal.cs](Assets/Script/Duel/UI/SettingsModal.cs), [MatchEndPresentationUI.cs](Assets/Script/Duel/UI/MatchEndPresentationUI.cs), [GameUI.cs](Assets/Script/Duel/UI/GameUI.cs) và [TutorialMatchController.cs](Assets/Script/Duel/Core/TutorialMatchController.cs), chuyển toàn bộ qua `StageController.EnsureRuntimeInstance(...)`.
  - Đồng bộ toàn bộ tài liệu [CORE_ARCHITECTURE.md](CORE_ARCHITECTURE.md) (Mục 1–8) theo kiến trúc đích 1-Scene `Main.unity` + 100% UI Prefab.

- **2026-12-08 (Đợt 9 — Bước 3 Hoàn thiện Kiến trúc 1-Scene `Main.unity` & `StartScreen`)**:
  - Chuyển màn khởi động `Start.unity` sang Prefab UI [StartScreen.prefab](Assets/Resources/UI/StartScreen.prefab) ([StartScreen.cs](Assets/Script/Duel/UI/StartScreen.cs) kế thừa `BaseScreen`, tạo tự động qua `StartScreenMainBuilder.cs` rồi gỡ Builder ở Đợt 10), giữ nguyên luồng 3 Video Intro (`Video1`, `video2` loop, `video3` outro) + `Press to start` + nhạc `BGM_Title`.
  - Tạo Scene duy nhất [Main.unity](Assets/Scenes/Main.unity) kèm [StageController.cs](Assets/Script/Duel/Core/StageController.cs) điều phối toàn bộ vòng đời game (`StartScreen` → `MenuScreen`/`LoadoutScreen` ↔ `Arena_Map1`/`Arena_Map2` Prefab) mà không cần `SceneManager.LoadScene`. Cập nhật `ProjectSettings/EditorBuildSettings.asset` chỉ giữ duy nhất `Assets/Scenes/Main.unity`.
  - Đấu nối luồng quay lại Menu / chơi lại trận / Map2 check vào `StageController` tại [MenuScreen.cs](Assets/Script/Duel/UI/MenuScreen.cs), [SettingsModal.cs](Assets/Script/Duel/UI/SettingsModal.cs), [MatchEndPresentationUI.cs](Assets/Script/Duel/UI/MatchEndPresentationUI.cs), [GameUI.cs](Assets/Script/Duel/UI/GameUI.cs), [TutorialMatchController.cs](Assets/Script/Duel/Core/TutorialMatchController.cs), [GameManager.cs](Assets/Script/Duel/Core/GameManager.cs), [SummonShotPassive.cs](Assets/Script/Duel/Combat/BowPassives/SummonShotPassive.cs), [BattleHudScreen.cs](Assets/Script/Duel/UI/BattleHudScreen.cs) và [PoolManager.cs](Assets/Script/Core/Pool/PoolManager.cs) (`CleanupAfterArenaUnload`).
  - Xóa sạch 12 script UI `SpriteRenderer` cũ không còn sử dụng (`MenuController`, `LoadoutSceneController`, `LoadoutSelectionUI`, `SkillCardSlotUI`, `BowCardSlotUI`, `SkillCollectionGridUI`, `LoadedSkillPanelUI`, `SkillDetailDisplayUI`, `BowInfoDisplayUI`, `MenuOptionBar`, `BackgroundScroller`, `StartSceneController`) cùng `.meta` và dòng `<Compile Include>` trong `Assembly-CSharp.csproj`.

- **2026-12-08 (Đợt 8 — Bước 2 chuyển 100% Core UI Prefab & Chuẩn hóa Tỉ lệ/Vị trí v3)**:
  - Chuyển toàn bộ Sảnh & Kho đồ từ `SpriteRenderer` sang UI Canvas Prefab chạy qua `Core UIManager` (`Screens` stack): [MenuScreen.cs](Assets/Script/Duel/UI/MenuScreen.cs), [LoadoutScreen.cs](Assets/Script/Duel/UI/LoadoutScreen.cs), [CanvasSkillCardSlot.cs](Assets/Script/Duel/UI/CanvasSkillCardSlot.cs), [CanvasSetOptionBar.cs](Assets/Script/Duel/UI/CanvasSetOptionBar.cs).
  - Thêm [LobbyCharacterStage.cs](Assets/Script/Duel/UI/LobbyCharacterStage.cs) (Camera phụ quay riêng `Character` xuất `RenderTexture` trong suốt cho `RawImage` trên `MenuScreen` / `LoadoutScreen`) và `MenuLoadoutPrefabBuilder.cs` (đã dọn ở Đợt 10) tự sinh `LobbyCharacterStage.prefab`, `MenuScreen.prefab`, `LoadoutScreen.prefab`.
  - Chuẩn hóa toàn bộ tỉ lệ 1:1 theo cảnh gốc (`BuilderVersion = 5`): thêm `ContentFrame` (`1920x1080` tự co giãn đồng đều theo tỉ lệ màn hình qua `FitContentFrameToRoot`), đồng bộ `pixelsPerUnitMultiplier` cho các `Image.Type.Sliced` theo `originalWorldScale`, chỉnh `PreviewCamera` (`ortho = 3.2f`, `Character` tại `(0,0,0)`, `RawImage` `691x691px`), phục hồi lưới 9 ô `BG_pattern_default` (`635x635`, giãn `680.4px`) xoay quanh tâm (`rotationSpeed = 2`), chuẩn hóa thanh `Option` `I..IV` trên `MenuScreen` (`(0, 117)`, `216x22`, đổi đúng cặp active/inactive `_174`/`_91` ở slot `III`, ẩn chữ tên cung dưới bệ theo đúng gốc), sửa `CanvasSkillCardSlot.SetupBow` ưu tiên `bow.BowSprite`, khởi tạo trống `SelectPlace` khi vào tab `Skill` (`ClearStaging`), đưa lưới `Loadout` về đúng `(513, -184)` với thẻ `97x175px` và sửa chuẩn toàn bộ tọa độ tab `Bow` + `SkillDetail`.
  - Rút gọn `Menu.unity` từ 1.33 MB (`SpriteRenderer` cũ) xuống 10.6 KB chỉ còn `Main Camera`, `Global Light 2D` và `LobbyBoot` (`MenuLobbyBoot.cs`, đã xóa ở Đợt 10).

- **2026-12-08 (Đợt 7 — Bước 1 chuyển 100% Core UI Prefab & 1 Scene)**:
  - Đóng gói toàn bộ HUD trận đấu thành [BattleHudScreen.prefab](Assets/Resources/UI/BattleHudScreen.prefab) ([BattleHudScreen.cs](Assets/Script/Duel/UI/BattleHudScreen.cs) kế thừa `BaseScreen`), nạp qua `UIManager` (`ShowScreenMessage`). Gỡ bỏ hoàn toàn cây `Canvas` HUD cứng trùng lặp khỏi `Map1.unity` và `Map2.unity`.
  - Cập nhật [UIManager.cs](Assets/Script/Core/UI/UIManager.cs) (`FindActiveHudRoot`, `HideAllScreensAsync`), [GameManager.cs](Assets/Script/Duel/Core/GameManager.cs) (`mapIndex`, `AssetLoader.Load`, mở `BattleHudScreen`), [CountdownDisplayUI.cs](Assets/Script/Duel/UI/CountdownDisplayUI.cs), [MatchTimerDisplayUI.cs](Assets/Script/Duel/UI/MatchTimerDisplayUI.cs), [MatchEndPresentationUI.cs](Assets/Script/Duel/UI/MatchEndPresentationUI.cs), [TutorialActivity.cs](Assets/Script/Duel/UI/TutorialActivity.cs) và [SettingsModal.cs](Assets/Script/Duel/UI/SettingsModal.cs) để dùng HUD trong ngăn `Screens`.
  - Đóng gói sẵn [Arena_Map1.prefab](Assets/Resources/Gameplay/Arena_Map1.prefab) và [Arena_Map2.prefab](Assets/Resources/Gameplay/Arena_Map2.prefab) phục vụ bước gộp về 1 Scene duy nhất (`Main.unity`).
  - Bổ sung **Mục 3.3** vào `CORE_ARCHITECTURE.md`: phân biệt chi tiết `SpriteRenderer` vs `Canvas` (`Screen Space Overlay`, `Screen Space Camera`, `World Space`) và cơ chế `RenderTexture + RawImage`.

- **2026-12-08 (Đợt 6)**:
  - Xóa bỏ scene `Loadout.unity` (đã gỡ khỏi `ProjectSettings/EditorBuildSettings.asset`), gộp toàn bộ cụm `LoadoutRoot` (`Stand`, `Character`, `BackButton`, `HelpButton`, `SwitchTab`, `LoadedSkillPanel`, `SelectPlace`, `SkillDetail`, `BG`, `PatternContainer`) vào thẳng `Menu.unity` ở trạng thái tắt sẵn (`m_IsActive: 0`), gom phần Sảnh vào `MenuView`.
  - Cập nhật `MenuController` và `LoadoutSceneController` chuyển qua lại tức thì ngay trong cùng Scene (`OpenEmbedded` / `ReturnFromLoadout`, hỗ trợ chọn thẳng slot khi bấm từ pedestal và phím `Escape` quay lại Menu), ưu tiên tìm component cục bộ trong container để không xung đột tên với nhau.
  - Ghi nhận giải đáp về cấu trúc Scene của `Eatventure` (`a__main-scene.unity`) và quy tắc khi nào nên tách Scene mới.

- **2026-12-08 (Đợt 5)**:
  - Sửa `GameManager.Start()` gọi lại `SetupAudio()` để dừng nhạc Lobby và phát nhạc nền trận đấu (`map1Bgm` / `map2Bgm`).
  - Bỏ tự sinh `BeforeSceneLoad` của `SkillAudioManager`, chuyển sang khởi tạo lười (`EnsureInstance`) khi bắt đầu phát âm thanh kỹ năng/bắn tên trong trận.
  - Ghi rõ phân biệt `Assets/Prefab/` (kéo thả qua `PoolManager.Rent(GameObject)`) với `Resources/` (`AssetLoader.LoadPrefab(key)`) vào `CORE_ARCHITECTURE.md`.
- **2026-12-08 (Đợt 4)**:
  - Gỡ bỏ `KeyBadge` (số `1..5`) và `EquippedBadge` (chữ `E`) khỏi `SkillCardSlotUI`, `LoadedSkillPanelUI` và `SkillCollectionGridUI`, giữ nguyên giao diện thẻ sạch gốc.
  - Sửa lỗi đang giữ kéo cuộn (`SkillCollectionGridUI.HandleScrollInput`) bị ngắt giữa chừng khi trỏ chuột trượt khỏi viền `BG` trước khi nhả tay.
  - Cập nhật `CORE_ARCHITECTURE.md`: bổ sung bảng vị trí runtime của các Manager (`DontDestroyOnLoad` vs Static Class vs Scene), giải thích chi tiết cơ chế Animation con trỏ/viền sáng bằng code (`Time.unscaledTime`), và mục 7 tổng hợp toàn bộ Q&A từ lịch sử dự án.
- **2026-12-08 (Đợt 3)**:
  - Siết chuẩn vùng bấm `SkillCardSlotUI.ContainsPoint()` theo đúng `baseRenderer.bounds` của thẻ bài thật và cập nhật `BoxCollider2D` khớp kích thước thẻ, sửa lỗi bấm ra nền ngoài vẫn dính slot.
  - Chuyển toàn bộ điểm tải tài nguyên cốt lõi (`UIManager`, `PlayerLoadoutManager`, `CharacterSkinManager`, `WorldButtonLabel`, `LoadoutSceneController`, `MenuController`, `LoadedSkillPanelUI`, `SkillCollectionGridUI`, `SkillCardSlotUI`, `TutorialActivity`, `HelpGuideActivity`) sang dùng `AssetLoader.Load<T>` để giữ cache xuyên scene, đồng thời tắt sớm tab ẩn ngay trong `LoadoutSceneController.Awake()`.
- **2026-12-08 (Đợt 2)**:
  - Sửa lỗi đơ/khựng khi chuyển giữa `Menu` và `Loadout` trong Unity Editor: bỏ `Resources.FindObjectsOfTypeAll<Transform>()`, dùng `SceneManager.LoadSceneAsync`, cache `SharedOutlineMaterials` trong `WorldButtonLabel`, bỏ quét `FindObjectsByType<Button>` mỗi 10 frame trong `ButtonAudioManager`, bỏ nạp trùng BGM trong `MenuController`, cache hierarchy/TMP trong `SkillCardSlotUI` và chống refresh grid trùng khung hình.
  - Cải tiến hiển thị Slot Skill tự động & chuyên nghiệp: thêm `ArrangeSlots()` + `KeyBadge` phím tắt trong `LoadedSkillPanelUI`, `ArrangeGridLayout()` + `EnsureSlotPool()` + `EquippedBadge` (`E`) trong `SkillCollectionGridUI`, và hiệu ứng phóng to mượt khi hover/chọn.
- **2026-12-08**:
  - Tạo mới tài liệu kiến trúc sống `CORE_ARCHITECTURE.md` tổng hợp toàn bộ hệ thống core (`PubSub`, `UnityScreenNavigator`, `PoolManager`, `GameManager`, `PlayerController`, `Tutorial`, `HelpGuide`).
  - Các nâng cấp gần nhất đã ghi nhận: đưa nút `PauseButtonHUD` & `HelpButton` (`?`) cứng vào Scene (`Map1`, `Map2`, `Menu`, `Loadout`); tạo sprite ngón tay nền trong suốt `TutorialFingerPointer.png`; thêm màn tối spotlight + viền sáng nút cho `TutorialActivity`; sửa lỗi lệch tọa độ khi mới vào bằng `playAnimation: false` và chiếu theo `spaceRect`; rút gọn chữ & tăng cỡ chữ bảng hướng dẫn.
