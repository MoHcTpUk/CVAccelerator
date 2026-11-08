using System.Globalization;
using System.Text;
using CvAccelerator.Core.Applications;

namespace CvAccelerator.Api.Contracts;

/// <summary>
/// The history as comma-separated values (RFC 4180): a header row, CRLF line endings, and fields with a comma, quote or
/// line break quoted with doubled quotes. Dates are in the given time zone, e.g. «2026-10-12 13:05».
/// </summary>
public static class ApplicationsCsv
{
    private static readonly string[] Headers =
        ["Дата подачи", "CV адаптировано", "Компания", "Вакансия", "Провайдер", "Агент", "Модель", "PDF", "Избранное", "Отказ", "Ответили", "Проигнорировали", "Цвет", "Комментарий", "ATS score", "ATS score базового CV", "Текст вакансии"];

    public static string Write(IEnumerable<ApplicationRecord> records, TimeZoneInfo timeZone)
    {
        var csv = new StringBuilder();
        AppendRow(csv, Headers);
        foreach (var r in records)
        {
            AppendRow(csv, [
                FormatDate(r.SubmittedAt, timeZone),
                FormatDate(r.AdaptedAt, timeZone),
                r.CompanyName,
                r.VacancyUrl,
                r.ProviderId,
                r.AgentId,
                r.ModelId,
                r.PdfFileName,
                r.IsFavorite ? "да" : "",
                r.IsRejected ? "да" : "",
                r.IsAnswered ? "да" : "",
                r.IsIgnored ? "да" : "",
                r.Color,
                r.Comment,
                r.AtsScore?.Overall.ToString("0.0", CultureInfo.InvariantCulture),
                r.AtsScore?.BaseOverall.ToString("0.0", CultureInfo.InvariantCulture),
                r.VacancyText,
            ]);
        }

        return csv.ToString();
    }

    private static string FormatDate(DateTimeOffset value, TimeZoneInfo timeZone) =>
        TimeZoneInfo.ConvertTime(value, timeZone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static void AppendRow(StringBuilder csv, IEnumerable<string?> fields)
    {
        csv.AppendJoin(',', fields.Select(Escape)).Append("\r\n");
    }

    private static string Escape(string? value)
    {
        value ??= "";
        return value.AsSpan().IndexOfAny(",\"\r\n") < 0 ? value : $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }
}
