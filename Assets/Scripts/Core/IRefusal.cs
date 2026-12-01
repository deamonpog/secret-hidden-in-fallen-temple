/// <summary>
/// Something that can tell the player why it cannot be used right now, such as an Npc that
/// already gave its clue. The interaction sensor picks the nearest such line while nothing
/// usable is in range, and the HUD shows it in the prompt box without the key.
/// </summary>
public interface IRefusal
{
    /// <summary>Why this player cannot interact now, or an empty string for no hint.</summary>
    string RefusalText(Player player);
}