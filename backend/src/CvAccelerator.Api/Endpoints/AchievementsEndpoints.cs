using CvAccelerator.Adaptation;
using CvAccelerator.Api.Contracts;

namespace CvAccelerator.Api.Endpoints;

/// <summary>The default achievements the UI prefills «Достижения по работе» with.</summary>
public static class AchievementsEndpoints
{
    public static RouteGroupBuilder MapAchievementsEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/achievements/default", GetDefaultAsync);
        return api;
    }

    /// <summary>The file is read on every request, so its edits show up without a restart.</summary>
    private static async Task<IResult> GetDefaultAsync(DefaultAchievements defaultAchievements, CancellationToken ct) =>
        TypedResults.Ok(new DefaultAchievementsDto(await defaultAchievements.ReadAsync(ct).ConfigureAwait(false)));
}
