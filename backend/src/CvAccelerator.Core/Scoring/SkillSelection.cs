namespace CvAccelerator.Core.Scoring;

/// <summary>
/// The user's choice of the vacancy skills to claim in the CV. Terms are compared case-insensitively.
/// </summary>
/// <param name="Selected">Must be in the visible text of the CV, even when absent from the candidate's data.</param>
/// <param name="Unselected">The other extracted terms.</param>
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
    /// Splits the extracted terms of <paramref name="keywords"/> by <paramref name="selected"/>, keeping their
    /// extracted spelling and posting order.
    /// </summary>
    /// <exception cref="ArgumentException">A selected term is not among the extracted ones.</exception>
    public static SkillSelection Create(JobKeywords keywords, IEnumerable<string> selected, bool unselectedAllowed)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        ArgumentNullException.ThrowIfNull(selected);

        var terms = keywords.AllTerms();
        var chosen = selected.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknown = chosen.Where(c => !terms.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        if (unknown.Count > 0)
            throw new ArgumentException($"Not among the extracted skills: {string.Join(", ", unknown)}.", nameof(selected));

        return new SkillSelection(
            [.. terms.Where(chosen.Contains)],
            [.. terms.Where(t => !chosen.Contains(t))],
            unselectedAllowed);
    }
}

/// <summary>An unselected skill found in the CV where the check does not remove it.</summary>
/// <param name="Term">The unselected term, as extracted.</param>
/// <param name="Path">The JSON path of the field, e.g. <c>work[0].highlights[1]</c> (<see cref="Cv.CvVisibleText"/>).</param>
public sealed record SkillViolation(string Term, string Path);
