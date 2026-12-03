using System.Text.Json;

namespace CvAccelerator.Api.Contracts;

/// <summary>Body of <c>POST /api/cv/length</c>: a JSON Resume object or a string containing it.</summary>
public sealed record CvLengthRequest(JsonElement? Cv);

/// <param name="Length">Visible characters of the CV (<see cref="Core.Cv.CvTextLength"/>).</param>
public sealed record CvLengthResponse(int Length);
