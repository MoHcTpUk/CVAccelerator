using System.Net;
using System.Text;
using CvAccelerator.Api.Contracts;
using CvAccelerator.Api.Endpoints;
using CvAccelerator.Core.Applications;
using Microsoft.Extensions.DependencyInjection;

namespace CvAccelerator.Api.Tests;

public sealed class ApplicationsCsvTests
{
    private static CancellationToken Ct => TestData.Ct;

    private static readonly DateTimeOffset Adapted = new(2026, 10, 12, 10, 0, 0, TimeSpan.Zero);

    private static ApplicationRecord Record(long id, string? company, string? url = null, string vacancy = "Senior .NET") =>
        new(id, $"job{id}", company, url, vacancy, "claude-code", "claude-sonnet-5-5", Adapted, Adapted.AddMinutes(5), $"cv-{id}.pdf");

    [Fact]
    public void Write_QuotesFieldsWithCommasQuotesAndLineBreaks()
    {
        var csv = ApplicationsCsv.Write(
            [
                Record(1, "ООО \"Рога, копыта\"", "https://x.example/1", "Line 1\nLine 2") with
                {
                    Comment = "Ждём ответа", Color = "green", IsFavorite = true, IsRejected = true, IsAnswered = true,
                },
                Record(2, null),
            ],
            TimeZoneInfo.Utc);

        csv.ShouldBe(
            "Дата подачи,CV адаптировано,Компания,Вакансия,Агент,Модель,PDF,Избранное,Отказ,Ответили,Цвет,Комментарий,Текст вакансии\r\n"
            + "2026-10-12 10:05,2026-10-12 10:00,\"ООО \"\"Рога, копыта\"\"\",https://x.example/1,claude-code,claude-sonnet-5-5,cv-1.pdf,да,да,да,green,Ждём ответа,\"Line 1\nLine 2\"\r\n"
            + "2026-10-12 10:05,2026-10-12 10:00,,,claude-code,claude-sonnet-5-5,cv-2.pdf,,,,,,Senior .NET\r\n");
    }

    [Fact]
    public void Write_ConvertsDatesToTheGivenTimeZone()
    {
        var plus3 = TimeZoneInfo.CreateCustomTimeZone("UTC+3", TimeSpan.FromHours(3), "UTC+3", "UTC+3");

        ApplicationsCsv.Write([Record(1, "Contoso")], plus3).ShouldContain("2026-10-12 13:05,2026-10-12 13:00,Contoso");
    }

    [Fact]
    public async Task Export_ReturnsWholeHistoryAsCsvAttachment()
    {
        await using var factory = new ApiFactory(settings: ApiFactory.LlmFree);
        using var client = factory.CreateClient();
        var store = factory.Services.GetRequiredService<IApplicationStore>();
        foreach (var company in new[] { "Contoso", "Яндекс" })
        {
            await store.AddAsync(
                new NewApplication($"job-{company}", company, null, "Vacancy", "claude-code", "claude-sonnet-5-5",
                    Adapted, Adapted.AddMinutes(5), "cv.pdf", "{}", [1]),
                Ct);
        }

        var response = await client.GetAsync(ApplicationsEndpoints.ExportPath, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");
        response.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        response.Content.Headers.ContentDisposition.FileNameStar.ShouldStartWith("applications-");
        var bytes = await response.Content.ReadAsByteArrayAsync(Ct);
        bytes.AsSpan(0, 3).ToArray().ShouldBe(Encoding.UTF8.GetPreamble());
        var lines = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Split("\r\n");
        lines.Length.ShouldBe(4);
        lines[0].ShouldStartWith("Дата подачи,");
        lines[1..3].ShouldContain(l => l.Contains(",Яндекс,", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Export_EmptyHistory_ReturnsHeaderOnly()
    {
        await using var factory = new ApiFactory(settings: ApiFactory.LlmFree);
        using var client = factory.CreateClient();

        var csv = await client.GetStringAsync(ApplicationsEndpoints.ExportPath, Ct);

        csv.TrimStart('﻿').ShouldBe(
            "Дата подачи,CV адаптировано,Компания,Вакансия,Агент,Модель,PDF,Избранное,Отказ,Ответили,Цвет,Комментарий,Текст вакансии\r\n");
    }
}
