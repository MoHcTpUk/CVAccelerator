using CvAccelerator.Core.Cv;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace CvAccelerator.Core.Tests;

public sealed class CompressOptionsTests
{
    [Fact]
    public void Defaults_apply_without_configuration()
    {
        var options = Options(new Dictionary<string, string?>());

        Assert.Equal(4000, options.MaxChars);
        Assert.Equal(2, options.MaxAttempts);
    }

    [Fact]
    public void Configuration_overrides_defaults()
    {
        var options = Options(new Dictionary<string, string?> { ["Adaptation:Compress:MaxChars"] = "3500" });

        Assert.Equal(3500, options.MaxChars);
    }

    [Theory]
    [InlineData("Adaptation:Compress:MaxChars", "0")]
    [InlineData("Adaptation:Compress:MaxAttempts", "0")]
    public void Invalid_values_are_rejected(string key, string value)
    {
        Assert.Throws<OptionsValidationException>(() => Options(new Dictionary<string, string?> { [key] = value }));
    }

    private static CompressOptions Options(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        using var provider = new ServiceCollection().AddCvCore(configuration).BuildServiceProvider();
        return provider.GetRequiredService<IOptions<CompressOptions>>().Value;
    }
}
