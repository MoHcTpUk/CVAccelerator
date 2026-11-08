using CvAccelerator.Api.Contracts;
using CvAccelerator.Api.Errors;
using CvAccelerator.Core.Sources;

namespace CvAccelerator.Api.Endpoints;

/// <summary>The user's list of vacancy sources: free-text name, the day it was last checked and a comment.</summary>
public static class SourcesEndpoints
{
    public const string SourceNotFoundDetail = "Источник не найден";
    public const string SourcesChangedDetail = "Список источников изменился, порядок не сохранён";

    public const int MaxNameLength = 2000;
    public const int MaxCommentLength = 4000;

    public static RouteGroupBuilder MapSourcesEndpoints(this RouteGroupBuilder api)
    {
        var sources = api.MapGroup("/sources");
        sources.MapGet("/", ListAsync);
        sources.MapPost("/", CreateAsync);
        sources.MapPut("/order", ReorderAsync);
        sources.MapPut("/{id:long}", UpdateAsync);
        sources.MapDelete("/{id:long}", DeleteAsync);
        return api;
    }

    private static async Task<IResult> ListAsync(ISourceStore sources, CancellationToken ct)
    {
        var records = await sources.ListAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(records.Select(SourceDto.From).ToList());
    }

    private static async Task<IResult> CreateAsync(SaveSourceRequest body, ISourceStore sources, CancellationToken ct)
    {
        var record = await sources.AddAsync(Validate(body), ct).ConfigureAwait(false);
        return TypedResults.Created($"/api/sources/{record.Id}", SourceDto.From(record));
    }

    private static async Task<IResult> ReorderAsync(ReorderSourcesRequest body, ISourceStore sources, CancellationToken ct)
    {
        if (body.Ids is null)
            throw new BadRequestException("ids: укажите порядок источников");
        if (body.Ids.Distinct().Count() != body.Ids.Count)
            throw new BadRequestException("ids: источники не должны повторяться");

        if (!await sources.ReorderAsync(body.Ids, ct).ConfigureAwait(false))
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: SourcesChangedDetail);

        return await ListAsync(sources, ct).ConfigureAwait(false);
    }

    private static async Task<IResult> UpdateAsync(long id, SaveSourceRequest body, ISourceStore sources, CancellationToken ct)
    {
        var record = await sources.UpdateAsync(id, Validate(body), ct).ConfigureAwait(false);
        return record is null ? NotFound() : TypedResults.Ok(SourceDto.From(record));
    }

    private static async Task<IResult> DeleteAsync(long id, ISourceStore sources, CancellationToken ct) =>
        await sources.DeleteAsync(id, ct).ConfigureAwait(false) ? TypedResults.NoContent() : NotFound();

    private static SourceValues Validate(SaveSourceRequest body)
    {
        var name = body.Name?.Trim();
        if (string.IsNullOrEmpty(name))
            throw new BadRequestException("name: укажите источник");
        if (name.Length > MaxNameLength)
            throw new BadRequestException($"name: не длиннее {MaxNameLength} символов");

        var comment = body.Comment?.Trim();
        if (comment?.Length > MaxCommentLength)
            throw new BadRequestException($"comment: не длиннее {MaxCommentLength} символов");

        return new SourceValues(name, body.LastCheckedOn, string.IsNullOrEmpty(comment) ? null : comment);
    }

    private static IResult NotFound() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: SourceNotFoundDetail);
}
