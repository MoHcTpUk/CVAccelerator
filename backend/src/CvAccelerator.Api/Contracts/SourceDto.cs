using CvAccelerator.Core.Sources;

namespace CvAccelerator.Api.Contracts;

/// <summary>Body of <c>POST /api/sources</c> and <c>PUT /api/sources/{id}</c>; an omitted date or comment is cleared.</summary>
public sealed record SaveSourceRequest(string? Name, DateOnly? LastCheckedOn, string? Comment);

/// <summary>Body of <c>PUT /api/sources/order</c>: ids of all the sources in the new order.</summary>
public sealed record ReorderSourcesRequest(IReadOnlyList<long>? Ids);

public sealed record SourceDto(long Id, string Name, DateOnly? LastCheckedOn, string? Comment)
{
    public static SourceDto From(SourceRecord record) =>
        new(record.Id, record.Name, record.LastCheckedOn, record.Comment);
}
