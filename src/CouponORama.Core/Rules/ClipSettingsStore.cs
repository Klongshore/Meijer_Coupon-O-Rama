using System.Text.Json;
using CouponORama.Core.Storage;

namespace CouponORama.Core.Rules;

/// <summary>The owner's optional settings.json. Missing properties keep their defaults.</summary>
public sealed record ClipSettings
{
    public int ClipBudget { get; init; } = 105;
    public double MinPauseSeconds { get; init; } = 3;
    public double MaxPauseSeconds { get; init; } = 27;
    public double ClipMinutesBeforeBreak { get; init; } = 17;
    public double BreakMinutes { get; init; } = 7;
}

public static class ClipSettingsStore
{
    private static readonly JsonSerializerOptions Options = new(JsonStore.Options)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Missing file gives the defaults. Throws FormatException for unreadable JSON or an invalid value.</summary>
    public static ClipSettings Load(string path)
    {
        if (!File.Exists(path))
            return new ClipSettings();

        ClipSettings settings;
        try
        {
            using var stream = File.OpenRead(path);
            settings = JsonSerializer.Deserialize<ClipSettings>(stream, Options) ?? new ClipSettings();
        }
        catch (JsonException ex)
        {
            throw new FormatException($"Could not read settings at {path}: {ex.Message}", ex);
        }

        if (settings.ClipBudget < 1)
            throw Invalid(path, "clipBudget must be at least 1.");
        if (settings.MinPauseSeconds < 0)
            throw Invalid(path, "minPauseSeconds must not be negative.");
        if (settings.MaxPauseSeconds < settings.MinPauseSeconds)
            throw Invalid(path, "maxPauseSeconds must not be less than minPauseSeconds.");
        if (settings.ClipMinutesBeforeBreak <= 0)
            throw Invalid(path, "clipMinutesBeforeBreak must be more than 0.");
        if (settings.BreakMinutes < 0)
            throw Invalid(path, "breakMinutes must not be negative.");
        return settings;
    }

    private static FormatException Invalid(string path, string message) =>
        new($"Invalid setting in {path}: {message}");
}
