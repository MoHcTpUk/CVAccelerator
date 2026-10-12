namespace CvAccelerator.Api.Errors;

/// <summary>Invalid request: becomes a 400 ProblemDetails with <see cref="Exception.Message"/> as <c>detail</c> (Russian).</summary>
public sealed class BadRequestException(string detail) : Exception(detail);
