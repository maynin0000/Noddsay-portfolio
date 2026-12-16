namespace Noddsay.Core
{
    // Choices carried from the lobby scenes into the race scene.
    public static class MatchSetup
    {
        public static readonly string[] Characters = new string[4];
        public static string Player1Character { get => Characters[0]; set => Characters[0] = value; }
        public static string Player2Character { get => Characters[1]; set => Characters[1] = value; }
        public static string Player3Character { get => Characters[2]; set => Characters[2] = value; }
        public static string Player4Character { get => Characters[3]; set => Characters[3] = value; }
        public static void Clear() => System.Array.Clear(Characters, 0, Characters.Length);
    }
}
