using ZBase.Foundation.PubSub;

namespace AOG.Duel
{
    // ==================== SCOPES (KÊNH PHÁT / NGHE THEO ZBase.Foundation.PubSub) ====================

    /// <summary>Kênh sự kiện diễn biến trận đấu (đếm ngược, giờ đấu, thắng thua).</summary>
    public readonly struct GameplayScope { }

    /// <summary>Kênh sự kiện trang bị, bộ kỹ năng, thẻ bài và skin.</summary>
    public readonly struct LoadoutScope { }

    /// <summary>Kênh sự kiện cài đặt hệ thống và âm thanh.</summary>
    public readonly struct SettingsScope { }

    // ==================== MATCH MESSAGES ====================

    /// <summary>Phát khi trạng thái trận đấu thay đổi (Waiting -> Countdown -> Playing -> Finished).</summary>
    public readonly struct MatchStateChangedMessage : IMessage
    {
        public readonly GameState State;
        public MatchStateChangedMessage(GameState state) => State = state;
    }

    /// <summary>Phát mỗi khung hình trong lúc đếm ngược vào trận.</summary>
    public readonly struct MatchCountdownChangedMessage : IMessage
    {
        public readonly float Remaining;
        public MatchCountdownChangedMessage(float remaining) => Remaining = remaining;
    }

    /// <summary>Phát khi đồng hồ thời gian còn lại của trận đấu cập nhật.</summary>
    public readonly struct MatchTimeChangedMessage : IMessage
    {
        public readonly float Remaining;
        public MatchTimeChangedMessage(float remaining) => Remaining = remaining;
    }

    /// <summary>Phát khi trận đấu kết thúc, kèm thông tin người thắng và 2 đấu thủ.</summary>
    public readonly struct MatchFinishedMessage : IMessage
    {
        public readonly PlayerController Winner;
        public readonly PlayerController PlayerOne;
        public readonly PlayerController PlayerTwo;

        public MatchFinishedMessage(PlayerController winner, PlayerController playerOne, PlayerController playerTwo)
        {
            Winner = winner;
            PlayerOne = playerOne;
            PlayerTwo = playerTwo;
        }
    }

    // ==================== LOADOUT / INVENTORY / SKIN MESSAGES ====================

    /// <summary>Phát khi cây cung đang trang bị thay đổi.</summary>
    public readonly struct BowChangedMessage : IMessage
    {
        public readonly BowData Bow;
        public BowChangedMessage(BowData bow) => Bow = bow;
    }

    /// <summary>Phát khi một ô kỹ năng (0..4) được thay đổi.</summary>
    public readonly struct SkillChangedMessage : IMessage
    {
        public readonly int Slot;
        public readonly SkillData Skill;

        public SkillChangedMessage(int slot, SkillData skill)
        {
            Slot = slot;
            Skill = skill;
        }
    }

    /// <summary>Phát khi bộ trang bị hiện tại có bất kỳ thay đổi nào.</summary>
    public readonly struct LoadoutChangedMessage : IMessage
    {
    }

    /// <summary>Phát khi người chơi chuyển giữa các Set kỹ năng (I, II, III, IV).</summary>
    public readonly struct ActiveSkillSetChangedMessage : IMessage
    {
        public readonly int ActiveSet;
        public ActiveSkillSetChangedMessage(int activeSet) => ActiveSet = activeSet;
    }

    /// <summary>Phát khi số thẻ hoặc cấp độ của một thẻ Cung/Kỹ năng thay đổi.</summary>
    public readonly struct CardInventoryChangedMessage : IMessage
    {
        public readonly string CardId;
        public CardInventoryChangedMessage(string cardId) => CardId = cardId;
    }

    /// <summary>Phát khi người chơi đổi Skin nhân vật.</summary>
    public readonly struct SkinChangedMessage : IMessage
    {
        public readonly CharacterSkinData Skin;
        public SkinChangedMessage(CharacterSkinData skin) => Skin = skin;
    }

    // ==================== SETTINGS MESSAGES ====================

    /// <summary>Phát khi người chơi kéo thanh âm lượng trong Cài đặt.</summary>
    public readonly struct AudioSettingsChangedMessage : IMessage
    {
        public readonly float MasterVolume;
        public readonly float BgmVolume;
        public readonly float SfxVolume;

        public AudioSettingsChangedMessage(float masterVolume, float bgmVolume, float sfxVolume)
        {
            MasterVolume = masterVolume;
            BgmVolume = bgmVolume;
            SfxVolume = sfxVolume;
        }
    }

    // ==================== TUTORIAL SCOPE & MESSAGES ====================

    /// <summary>Kênh sự kiện dành riêng cho hệ thống hướng dẫn tân thủ (Tutorial).</summary>
    public readonly struct TutorialScope { }

    /// <summary>Vùng HUD cần mũi tên/khung chỉ dẫn trong Tutorial.</summary>
    public enum TutorialHighlightTarget
    {
        None = 0,
        Move = 1,
        Skills = 2,
        Dodge = 3,
        HudHealthTimer = 4
    }

    /// <summary>Phát từ TutorialMatchController sang TutorialActivity mỗi khi đổi bước hoặc hoàn thành thao tác.</summary>
    public readonly struct TutorialStepUpdatedMessage : IMessage
    {
        public readonly int StepIndex;
        public readonly int TotalSteps;
        public readonly string Title;
        public readonly string Description;
        public readonly string ActionHint;
        public readonly string NextButtonLabel;
        public readonly TutorialHighlightTarget HighlightTarget;
        public readonly bool StepGoalCompleted;
        public readonly bool SpotlightDimActive;

        public TutorialStepUpdatedMessage(
            int stepIndex,
            int totalSteps,
            string title,
            string description,
            string actionHint,
            string nextButtonLabel,
            TutorialHighlightTarget highlightTarget,
            bool stepGoalCompleted,
            bool spotlightDimActive = false)
        {
            StepIndex = stepIndex;
            TotalSteps = totalSteps;
            Title = title;
            Description = description;
            ActionHint = actionHint;
            NextButtonLabel = nextButtonLabel;
            HighlightTarget = highlightTarget;
            StepGoalCompleted = stepGoalCompleted;
            SpotlightDimActive = spotlightDimActive;
        }
    }

    /// <summary>Phát khi người chơi bấm nút Tiếp tục / Hoàn thành trên TutorialActivity.</summary>
    public readonly struct TutorialAdvanceRequestedMessage : IMessage { }

    /// <summary>Phát khi người chơi bấm nút Bỏ qua / Về Menu trên TutorialActivity.</summary>
    public readonly struct TutorialSkipRequestedMessage : IMessage { }

    /// <summary>Phát khi chuyển tab giữa Skill và Bow để HelpGuideActivity tự cập nhật mũi tên chỉ dẫn.</summary>
    public readonly struct HelpGuideContextChangedMessage : IMessage
    {
        public readonly HelpGuideTab Tab;
        public HelpGuideContextChangedMessage(HelpGuideTab tab) => Tab = tab;
    }
}
