namespace CvAccelerator.Api.Contracts;

/// <summary>
/// The candidate's data kept between jobs («Исходные данные» in the UI). <see cref="BaseCv"/> is JSON Resume as the user
/// wrote it, null until it is saved; <see cref="Achievements"/> is empty until saved.
/// </summary>
public sealed record ProfileDto(string? BaseCv, string Achievements);

/// <summary>Body of <c>PUT /api/profile/base-cv</c> and <c>PUT /api/profile/achievements</c>.</summary>
public sealed record UpdateProfileTextRequest(string? Text);
