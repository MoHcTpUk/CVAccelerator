using CvAccelerator.Api.Contracts;
using CvAccelerator.Api.Errors;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.UserTexts;

namespace CvAccelerator.Api.Endpoints;

/// <summary>
/// The base CV and the achievements the UI edits in «Исходные данные» and saves as the user types; kept in the
/// database. Each save returns the whole profile.
/// </summary>
public static class ProfileEndpoints
{
    public const int MaxTextLength = 100_000;

    public static RouteGroupBuilder MapProfileEndpoints(this RouteGroupBuilder api)
    {
        var profile = api.MapGroup("/profile");
        profile.MapGet("/", GetAsync);
        profile.MapPut("/base-cv", UpdateBaseCvAsync);
        profile.MapPut("/achievements", UpdateAchievementsAsync);
        return api;
    }

    private static async Task<IResult> GetAsync(IUserTextStore store, CancellationToken ct) =>
        TypedResults.Ok(await ReadAsync(store, ct).ConfigureAwait(false));

    /// <summary>Only a CV that parses is saved; its text is kept as is.</summary>
    private static async Task<IResult> UpdateBaseCvAsync(UpdateProfileTextRequest body, IUserTextStore store, CancellationToken ct)
    {
        var text = ValidateText(body.Text);
        try
        {
            CvJson.Parse(text);
        }
        catch (CvJsonException ex)
        {
            throw new BadRequestException("text: " + ex.Message);
        }

        await store.SaveAsync(UserTextKeys.BaseCv, text, ct).ConfigureAwait(false);
        return TypedResults.Ok(await ReadAsync(store, ct).ConfigureAwait(false));
    }

    /// <summary>Any text, an empty one too: then a job gets no achievements.</summary>
    private static async Task<IResult> UpdateAchievementsAsync(
        UpdateProfileTextRequest body, IUserTextStore store, CancellationToken ct)
    {
        await store.SaveAsync(UserTextKeys.Achievements, ValidateText(body.Text), ct).ConfigureAwait(false);
        return TypedResults.Ok(await ReadAsync(store, ct).ConfigureAwait(false));
    }

    private static string ValidateText(string? text) =>
        text switch
        {
            null => throw new BadRequestException("text: поле обязательно"),
            { Length: > MaxTextLength } => throw new BadRequestException($"text: не длиннее {MaxTextLength} символов"),
            _ => text,
        };

    private static async Task<ProfileDto> ReadAsync(IUserTextStore store, CancellationToken ct) =>
        new(
            await store.GetAsync(UserTextKeys.BaseCv, ct).ConfigureAwait(false),
            await store.GetAsync(UserTextKeys.Achievements, ct).ConfigureAwait(false) ?? "");
}
