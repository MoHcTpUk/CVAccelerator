using CvAccelerator.Core.Scoring;
using Xunit;

namespace CvAccelerator.Core.Tests;

public sealed class TermMatcherTests
{
    [Theory]
    [InlineData("Built services in JavaScript", "Java", false)]
    [InlineData("Built services in Java and Go", "java", true)]
    [InlineData("Spring Boot, Kafka", "Spring", true)]
    [InlineData("Used C# daily", "C#", true)]
    [InlineData("Kubernetes (basic)", "kubernetes", true)]
    [InlineData("anything", "  ", false)]
    public void Matches_whole_words_ignoring_case(string text, string term, bool expected)
    {
        Assert.Equal(expected, TermMatcher.Contains(text, term));
    }
}
