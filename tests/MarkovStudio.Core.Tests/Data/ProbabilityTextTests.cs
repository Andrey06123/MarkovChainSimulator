using MarkovStudio.Data;

namespace MarkovStudio.Tests.Data;

public class ProbabilityTextTests
{
    [Theory]
    [InlineData("0.25", 0.25)]
    [InlineData("0,25", 0.25)]
    [InlineData("  .5 ", 0.5)]
    [InlineData("1", 1.0)]
    [InlineData("1e-3", 0.001)]
    [InlineData("25%", 0.25)]
    [InlineData("12,5 %", 0.125)]
    [InlineData("1/4", 0.25)]
    [InlineData(" 3 / 8 ", 0.375)]
    [InlineData("", 0.0)]
    [InlineData("   ", 0.0)]
    [InlineData("1.5", 1.5)]     // parses; range is the validator's concern
    [InlineData("-0.2", -0.2)]
    public void TryParse_AcceptsSupportedFormats(string text, double expected)
    {
        Assert.True(ProbabilityText.TryParse(text, out double value, out string? error));
        Assert.Null(error);
        Assert.Equal(expected, value, 15);
    }

    [Fact]
    public void TryParse_FractionIsExactDivision()
    {
        Assert.True(ProbabilityText.TryParse("1/3", out double value, out _));
        Assert.Equal(1.0 / 3.0, value);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0.2.3")]
    [InlineData("1/0")]
    [InlineData("1/2/3")]
    [InlineData("/2")]
    [InlineData("%")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1e400")]
    [InlineData("1,000.5")]
    public void TryParse_RejectsInvalidText(string text)
    {
        Assert.False(ProbabilityText.TryParse(text, out _, out string? error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Parse_ThrowsFormatExceptionWithMessage()
    {
        var ex = Assert.Throws<FormatException>(() => ProbabilityText.Parse("oops"));
        Assert.Contains("oops", ex.Message);
    }

    [Theory]
    [InlineData(0.25, "0.25")]
    [InlineData(1.0, "1")]
    [InlineData(0.0, "0")]
    [InlineData(1.0 / 3.0, "0.3333333333")]
    public void Format_IsInvariantAndCompact(double value, string expected)
        => Assert.Equal(expected, ProbabilityText.Format(value));

    [Fact]
    public void FormatForMessage_UsesScientificForTinyValues()
        => Assert.Equal("1.5E-7", ProbabilityText.FormatForMessage(1.5e-7));
}
