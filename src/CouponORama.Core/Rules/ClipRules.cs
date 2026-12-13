namespace CouponORama.Core.Rules;

/// <summary>The owner's Clip rules, loaded from rules.json (see CONTEXT.md).</summary>
public sealed record ClipRules
{
    public IReadOnlyList<string> Departments { get; init; } = [];
    public IReadOnlyList<string> AllowKeywords { get; init; } = [];
    public IReadOnlyList<string> BlockKeywords { get; init; } = [];

    /// <summary>Brands the owner always counts as bought (tier 1), even if Buy Again doesn't list them.</summary>
    public IReadOnlyList<string> Brands { get; init; } = [];

    /// <summary>Meijer's own labels, left out of the brands the owner has bought. Null means the default list.</summary>
    public IReadOnlyList<string>? StoreBrands { get; init; }

    public static readonly IReadOnlyList<string> DefaultStoreBrands =
        ["Meijer", "True Goodness", "Purple Cow", "Frederik's", "Meijer Naturals", "Meijer Gold"];

    public IReadOnlyList<string> StoreBrandsOrDefault => StoreBrands ?? DefaultStoreBrands;
}
