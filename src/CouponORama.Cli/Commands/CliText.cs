namespace CouponORama.Cli.Commands;

internal static class CliText
{
    /// <summary>Shortens text to at most <paramref name="max"/> characters, ending in "…" when cut.</summary>
    public static string Truncate(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
