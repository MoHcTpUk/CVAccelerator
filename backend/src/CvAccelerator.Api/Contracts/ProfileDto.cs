namespace CvAccelerator.Api.Contracts;

/// <summary>
/// The candidate's data kept between jobs («Исходные данные» in the UI). <see cref="BaseCv"/> is JSON Resume as the user
/// wrote it, null until it is saved.
/// </summary>
public sealed record ProfileDto(string? BaseCv);

/// <summary>Body of <c>PUT /api/profile/base-cv</c>.</summary>
public sealed record UpdateProfileTextRequest(string? Text);
