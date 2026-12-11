using System.Windows.Media;

namespace WoWCharacterTracker.Ui;

// Alliance blue and Horde red for the faction glow at the top of a character's details. Muted a
// little so it sits next to class colors without fighting them, and fixed like class colors, so it
// reads the same in every theme. One frozen brush each.
static class FactionColors
{
    static readonly Color Alliance = Color.FromRgb(0x3E, 0x7B, 0xE0);
    static readonly Color Horde = Color.FromRgb(0xCC, 0x3B, 0x33);

    static readonly Dictionary<string, LinearGradientBrush> Glows = new()
    {
        [Factions.Alliance] = Make(Alliance),
        [Factions.Horde] = Make(Horde),
    };

    public static Brush? Glow(string faction) => Glows.TryGetValue(faction, out var b) ? b : null;

    static LinearGradientBrush Make(Color c)
    {
        var glow = new LinearGradientBrush(Color.FromArgb(0x2E, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90);
        glow.Freeze();
        return glow;
    }
}
