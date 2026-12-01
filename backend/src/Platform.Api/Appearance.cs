using System.Text.RegularExpressions;

namespace Platform.Api;

// Kullanıcı teması kuralları. Hazır renk adları arayüzdeki (frontend/src/theme.tsx) listeyle aynıdır.
public static class Appearance
{
    public static readonly string[] Presets = { "esenn", "kelebek", "okyanus", "lavanta", "gunbatimi", "orman", "bordo", "grafit" };
    public static readonly string[] Modes = { "system", "light", "dark" };
    private static readonly Regex Hex = new("^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);

    // Geçerliyse normalize edilmiş değeri, değilse null döner
    public static string? CleanColor(string? c)
    {
        c = c?.Trim();
        if (string.IsNullOrEmpty(c)) return null;
        if (Presets.Contains(c)) return c;
        return Hex.IsMatch(c) ? c.ToLowerInvariant() : null;
    }

    public static string? CleanMode(string? m) => m is not null && Modes.Contains(m) ? m : null;
}
