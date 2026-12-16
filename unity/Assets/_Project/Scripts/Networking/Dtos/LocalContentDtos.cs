namespace Noddsay.Networking.Dtos
{
    public sealed class UnlockCondition { public string name, description, metricCode; public long targetValue; public Newtonsoft.Json.Linq.JObject condition; public bool active; }
    public sealed class GameCharacter
    {
        public string characterId, name, assetKey, unlockedAt, unlockAchievementId;
        public bool isDefault, active, unlocked;
        public UnlockCondition unlockCondition;
    }
    public sealed class CharacterList { public GameCharacter[] characters; }
    public sealed class ItemMotionRule { public string motionId, motionCode, purpose; }
    public sealed class GameItem { public string itemId, name, effectType, targetType; public int? durationMs; public bool active; public ItemMotionRule[] motionRules; }
    public sealed class ItemList { public GameItem[] items; }
    public sealed class GameMotion { public string motionId, motionCode, name, description; }
    public sealed class MotionList { public GameMotion[] motions; }
    public sealed class AchievementProgress
    {
        public string achievementId, name, description, metricCode, achievedAt, updatedAt;
        public long targetValue, progressValue;
        public Newtonsoft.Json.Linq.JObject condition;
    }
    public sealed class AchievementList { public AchievementProgress[] achievements; }
    public sealed class ItemCount { public string itemId; public int count; }
    public sealed class ProgressEvent
    {
        public string mapId, mapVersion, rulesVersion;
        public bool completed;
        public ItemCount[] itemUses, itemCounters;
    }
    public sealed class ProgressReceipt
    {
        public string eventId, acceptedAt;
        public AchievementProgress[] achievements;
        public string[] unlockedCharacterIds;
    }
}
