namespace Game.Bootstrap;

/// <summary>The command line asked for a character or a save that can't be played, so the game doesn't start: another in its place would be a surprise.</summary>
public sealed class GameStartRefusedException(string message) : Exception(message);
