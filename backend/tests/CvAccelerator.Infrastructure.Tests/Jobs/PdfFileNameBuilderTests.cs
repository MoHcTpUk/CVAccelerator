using CvAccelerator.Core.Cv;
using CvAccelerator.Infrastructure.Jobs;
using Microsoft.Extensions.Time.Testing;

namespace CvAccelerator.Infrastructure.Tests.Jobs;

public sealed class PdfFileNameBuilderTests
{
    [Theory]
    [InlineData("Northwind Health", "northwind-health")]
    [InlineData("  --Acme, Inc.--  ", "acme-inc")]
    [InlineData("Яндекс Практикум", "яндекс-практикум")]
    [InlineData("Ünïcødé GmbH & Co. KG", "ünïcødé-gmbh-co-kg")]
    [InlineData("A__B   C", "a-b-c")]
    [InlineData("!!!", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Slugify(string? input, string expected) =>
        PdfFileNameBuilder.Slugify(input).ShouldBe(expected);

    [Fact]
    public void Slugify_TruncatesTo40_WithoutTrailingDash()
    {
        var slug = PdfFileNameBuilder.Slugify(new string('a', 39) + " bcdef");

        slug.ShouldBe(new string('a', 39));
        PdfFileNameBuilder.Slugify(new string('x', 100)).Length.ShouldBe(PdfFileNameBuilder.MaxSlugLength);
    }

    [Fact]
    public void Build_UsesLocalDate()
    {
        // 23:30 UTC on Oct 11 is already Oct 12 in UTC+3.
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 10, 11, 23, 30, 0, TimeSpan.Zero));
        time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("UTC+3", TimeSpan.FromHours(3), "UTC+3", "UTC+3"));
        var builder = new PdfFileNameBuilder(time);

        builder.Build(new CvDocument { Meta = new CvMeta { TargetCompany = "Northwind Health" } })
            .ShouldBe("cv-northwind-health-2026-10-12.pdf");
        builder.Build(new CvDocument()).ShouldBe("cv-2026-10-12.pdf");
        builder.Build(null).ShouldBe("cv-2026-10-12.pdf");
    }
}
