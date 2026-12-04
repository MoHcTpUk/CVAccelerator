using System.Text.Json.Serialization;

namespace CvAccelerator.Core.Scoring;

/// <summary>
/// The user's choice of the vacancy skills to claim in the CV. Terms are compared case-insensitively.
/// </summary>
/// <param name="Selected">Must be in the visible text of the CV, even when absent from the candidate's data.</param>
/// <param name="Unselected">The extracted terms left to the policy: neither selected nor <see cref="Excluded"/>.</param>
/// <param name="UnselectedAllowed">
/// <see cref="Jobs.InventionPolicy.Skills"/> at the moment of the choice: <c>true</c> — the agent may use unselected terms
/// if space allows; <c>false</c> — they must not be in the CV at all.
/// </param>
public sealed record SkillSelection(
    IReadOnlyList<string> Selected,
    IReadOnlyList<string> Unselected,
    bool UnselectedAllowed)
{
    /// <summary>
    /// Terms the user excluded: they must not be in the CV whatever <see cref="UnselectedAllowed"/> is, even when the base
    /// CV has them. Empty in a choice saved before the exclusion existed.
    /// </summary>
    public IReadOnlyList<string> Excluded { get; init; } = [];

    /// <summary>The terms that must not be in the visible text: the excluded ones, and the unselected ones unless allowed.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Forbidden => UnselectedAllowed ? Excluded : [.. Excluded, .. Unselected];

    /// <summary>The terms the agent may use only if space allows: the unselected ones when allowed.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Secondary => UnselectedAllowed ? Unselected : [];

    /// <summary>
    /// Splits the extracted terms of <paramref name="keywords"/> by <paramref name="selected"/> and
    /// <paramref name="excluded"/>, keeping their extracted spelling and posting order.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// A selected or excluded term is not among the extracted ones (<see cref="ArgumentException.ParamName"/> names the
    /// list).
    /// </exception>
    /// <exception cref="SkillSelectionConflictException">A term is both selected and excluded.</exception>
    public static SkillSelection Create(
        JobKeywords keywords, IEnumerable<string> selected, bool unselectedAllowed, IEnumerable<string>? excluded = null)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        ArgumentNullException.ThrowIfNull(selected);

        var terms = keywords.AllTerms();
        var chosen = Known(terms, selected, nameof(selected));
        var dropped = Known(terms, excluded ?? [], nameof(excluded));
        var both = terms.Where(t => chosen.Contains(t) && dropped.Contains(t)).ToList();
        if (both.Count > 0)
            throw new SkillSelectionConflictException(both);

        return new SkillSelection(
            [.. terms.Where(chosen.Contains)],
            [.. terms.Where(t => !chosen.Contains(t) && !dropped.Contains(t))],
            unselectedAllowed)
        {
            Excluded = [.. terms.Where(dropped.Contains)],
        };
    }

    private static HashSet<string> Known(IReadOnlyList<string> terms, IEnumerable<string> given, string paramName)
    {
        var set = given.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknown = set.Where(c => !terms.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        if (unknown.Count > 0)
            throw new ArgumentException($"Not among the extracted skills: {string.Join(", ", unknown)}.", paramName);
        return set;
    }
}

/// <summary>The same term is both selected and excluded.</summary>
public sealed class SkillSelectionConflictException(IReadOnlyList<string> terms)
    : ArgumentException($"Both selected and excluded: {string.Join(", ", terms)}.", "excluded")
{
    /// <summary>The terms in both lists.</summary>
    public IReadOnlyList<string> Terms { get; } = terms;
}

/// <summary>A forbidden skill (<see cref="SkillSelection.Forbidden"/>) found in the CV where the check does not remove it.</summary>
/// <param name="Term">The forbidden term, as extracted.</param>
/// <param name="Path">The JSON path of the field, e.g. <c>work[0].highlights[1]</c> (<see cref="Cv.CvVisibleText"/>).</param>
public sealed record SkillViolation(string Term, string Path);
