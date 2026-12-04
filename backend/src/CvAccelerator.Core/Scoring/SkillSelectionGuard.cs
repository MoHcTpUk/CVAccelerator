using CvAccelerator.Core.Cv;

namespace CvAccelerator.Core.Scoring;

/// <summary>What <see cref="SkillSelectionGuard.Apply"/> did to the CV.</summary>
/// <param name="Cv">The checked CV.</param>
/// <param name="Violations">Forbidden terms left in the visible text, with their places.</param>
/// <param name="Added">Selected terms that were missing and were added to <c>skills</c>.</param>
/// <param name="Removed"><c>skills</c> items removed because they contain a forbidden term.</param>
public sealed record SkillGuardResult(
    CvDocument Cv,
    IReadOnlyList<SkillViolation> Violations,
    IReadOnlyList<string> Added,
    IReadOnlyList<string> Removed)
{
    /// <summary>A line for the step's report; <c>null</c> when nothing was changed or found.</summary>
    public string? Report
    {
        get
        {
            var parts = new List<string>();
            if (Added.Count > 0)
                parts.Add($"Дописаны в навыки отмеченные: {string.Join(", ", Added)}.");
            if (Removed.Count > 0)
                parts.Add($"Удалены из навыков запрещённые: {string.Join(", ", Removed)}.");
            if (Violations.Count > 0)
                parts.Add($"Запрещённые навыки остались в тексте: {SkillSelectionGuard.Describe(Violations)}.");
            return parts.Count == 0 ? null : string.Join(" ", parts);
        }
    }
}

/// <summary>
/// The deterministic check of a CV against the user's <see cref="SkillSelection"/>: a pure function used after every
/// step that changes the CV through the LLM, and on review approval (<see cref="FindViolations"/> only). A term is in the
/// CV when <see cref="TermMatcher.Contains"/> finds it in a visible field (<see cref="CvVisibleText"/>).
/// </summary>
public static class SkillSelectionGuard
{
    /// <summary>The group selected skills are added to when the CV has no <c>skills</c> groups.</summary>
    public const string NewGroupName = "Skills";

    /// <summary>
    /// Removes the <c>skills</c> keywords that contain a forbidden term (<see cref="SkillSelection.Forbidden"/>: excluded,
    /// and unselected unless allowed) and the groups left empty; then adds missing selected terms to the last
    /// <c>skills</c> group; then lists the forbidden terms left anywhere in the visible text. Summary, highlights and group names are never changed.
    /// </summary>
    public static SkillGuardResult Apply(CvDocument cv, SkillSelection selection)
    {
        ArgumentNullException.ThrowIfNull(cv);
        ArgumentNullException.ThrowIfNull(selection);

        var removed = new List<string>();
        var forbidden = selection.Forbidden;
        if (forbidden.Count > 0)
            cv = RemoveForbidden(cv, forbidden, removed);

        var added = new List<string>();
        foreach (var term in selection.Selected)
        {
            if (!InVisibleText(cv, term))
            {
                cv = AddToSkills(cv, term);
                added.Add(term);
            }
        }

        return new SkillGuardResult(cv, FindViolations(cv, selection), added, removed);
    }

    /// <summary>Forbidden terms (<see cref="SkillSelection.Forbidden"/>) in the visible text.</summary>
    public static IReadOnlyList<SkillViolation> FindViolations(CvDocument cv, SkillSelection selection)
    {
        ArgumentNullException.ThrowIfNull(cv);
        ArgumentNullException.ThrowIfNull(selection);

        var forbidden = selection.Forbidden;
        if (forbidden.Count == 0)
            return [];

        var fields = CvVisibleText.Enumerate(cv).ToList();
        return
        [
            .. forbidden.SelectMany(term => fields
                .Where(f => TermMatcher.Contains(f.Text, term))
                .Select(f => new SkillViolation(term, f.Path))),
        ];
    }

    /// <summary>"Kubernetes (work[0].highlights[1]), Docker (basics.summary)".</summary>
    public static string Describe(IEnumerable<SkillViolation> violations) =>
        string.Join(", ", violations.Select(v => $"{v.Term} ({v.Path})"));

    private static CvDocument RemoveForbidden(CvDocument cv, IReadOnlyList<string> unselected, List<string> removed)
    {
        if (cv.Skills is not { Count: > 0 } skills)
            return cv;

        var changed = false;
        var kept = new List<CvSkill>();
        foreach (var skill in skills)
        {
            if (skill?.Keywords is not { Count: > 0 } keywords)
            {
                kept.Add(skill!);
                continue;
            }

            var remaining = keywords.Where(k => k is null || !unselected.Any(t => TermMatcher.Contains(k, t))).ToList();
            if (remaining.Count == keywords.Count)
            {
                kept.Add(skill);
                continue;
            }

            changed = true;
            removed.AddRange(keywords.Except(remaining).Where(k => k is not null));
            if (remaining.Any(k => !string.IsNullOrWhiteSpace(k)))
                kept.Add(skill with { Keywords = remaining });
        }

        return changed ? cv with { Skills = kept } : cv;
    }

    private static bool InVisibleText(CvDocument cv, string term) =>
        CvVisibleText.Enumerate(cv).Any(f => TermMatcher.Contains(f.Text, term));

    private static CvDocument AddToSkills(CvDocument cv, string term)
    {
        var skills = (cv.Skills ?? []).ToList();
        var last = skills.FindLastIndex(s => s?.Keywords is { Count: > 0 });
        if (last < 0)
        {
            skills.Add(new CvSkill { Name = NewGroupName, Keywords = [term] });
        }
        else
        {
            var group = skills[last];
            skills[last] = group with { Keywords = [.. group.Keywords ?? [], term] };
        }

        return cv with { Skills = skills };
    }
}
