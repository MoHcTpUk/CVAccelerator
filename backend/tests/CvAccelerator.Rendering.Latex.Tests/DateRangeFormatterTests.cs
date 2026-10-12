using System.Globalization;

namespace CvAccelerator.Rendering.Latex.Tests;

public sealed class DateRangeFormatterTests
{
    [Theory]
    [InlineData("2022-03", null, "Mar 2022 -- Present")]
    [InlineData("2013", "2017", "2013 -- 2017")]
    [InlineData("2020-09-15", "2022-02-01", "Sep 2020 -- Feb 2022")]
    [InlineData("2017-09", "2020-09", "Sep 2017 -- Sep 2020")]
    [InlineData(null, "2017", "2017")]
    [InlineData(null, null, "")]
    [InlineData("", " ", "")]
    public void Format_Ranges(string? start, string? end, string expected)
    {
        DateRangeFormatter.Format(start, end).ShouldBe(expected);
    }

    [Theory]
    [InlineData("Summer 2019", "Summer 2019")]
    [InlineData("2019-13", "2019-13")]
    [InlineData("2019_Q1 & more", @"2019\_Q1 \& more")]
    public void FormatDate_UnrecognizedString_IsReturnedEscaped(string input, string expected)
    {
        DateRangeFormatter.FormatDate(input).ShouldBe(expected);
    }

    [Fact]
    public void Format_UnrecognizedStart_IsKeptInRange()
    {
        DateRangeFormatter.Format("Fall 2019", "2020-05").ShouldBe("Fall 2019 -- May 2020");
    }

    [Fact]
    public void Format_UnderRussianCulture_MonthsStayEnglish()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
            DateRangeFormatter.Format("2022-03", "2023-12-31").ShouldBe("Mar 2022 -- Dec 2023");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
