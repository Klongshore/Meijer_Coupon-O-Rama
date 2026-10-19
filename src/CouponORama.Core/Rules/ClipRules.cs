namespace CouponORama.Core.Rules;

/// <summary>The owner's Clip rules, loaded from rules.json (see CONTEXT.md).</summary>
public sealed record ClipRules
{
    public IReadOnlyList<string> Departments { get; init; } = [];
    public IReadOnlyList<string> AllowKeywords { get; init; } = [];
    public IReadOnlyList<string> BlockKeywords { get; init; } = [];
}
