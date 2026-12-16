namespace Noddsay.Networking.Dtos
{
    public sealed class Checkpoint { public string checkpointId, checkpointCode, type; public int sequence; public string[] nextCheckpointCodes; }
    public sealed class GameMap
    {
        public string mapId, mapVersion, rulesVersion, name, sceneKey, updatedAt;
        public bool active;
        public Checkpoint[] checkpoints;
    }
    public sealed class MapList { public GameMap[] maps; }
}
