using CvAccelerator.Api.Contracts;
using CvAccelerator.Core.Cv;

namespace CvAccelerator.Api.Endpoints;

/// <summary>Stateless CV helpers for the UI.</summary>
public static class CvEndpoints
{
    public static RouteGroupBuilder MapCvEndpoints(this RouteGroupBuilder api)
    {
        var cv = api.MapGroup("/cv");
        cv.MapPost("/length", GetLength);
        return api;
    }

    /// <summary>The CV's length in visible characters, the same count the one-page limit uses; 400 on invalid JSON.</summary>
    private static IResult GetLength(CvLengthRequest body) =>
        TypedResults.Ok(new CvLengthResponse(CvTextLength.Count(JobsEndpoints.ParseCv(body.Cv, "cv"))));
}
