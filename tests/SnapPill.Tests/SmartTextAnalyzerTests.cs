using SnapPill.Core;
using Xunit;

namespace SnapPill.Tests;

public class SmartTextAnalyzerTests
{
    [Fact]
    public void Analyze_DetectsUrlAndNormalizesBareDomain()
    {
        var full = SmartTextAnalyzer.Analyze("https://github.com/hoangquocviet-dev/snappill");
        Assert.True(full.IsUrl);
        Assert.Equal("https://github.com/hoangquocviet-dev/snappill", full.NormalizedUrl);

        var bare = SmartTextAnalyzer.Analyze("github.com/hoangquocviet-dev");
        Assert.True(bare.IsUrl);
        Assert.Equal("https://github.com/hoangquocviet-dev", bare.NormalizedUrl);
    }

    [Fact]
    public void Analyze_DetectsHexColorChip()
    {
        var res = SmartTextAnalyzer.Analyze("#6366F1");
        Assert.NotNull(res.InstantChip);
        Assert.Equal("#6366F1", res.InstantChip!.HexColorPreview);
        Assert.Equal("rgb(99, 102, 241)", res.InstantChip.CopyValue);
    }

    [Theory]
    [InlineData("$29.99")]
    [InlineData("2347$")]
    [InlineData("2347 $")]
    [InlineData("50€")]
    [InlineData("249 USD")]
    public void Analyze_DetectsCurrencyToVndChip(string input)
    {
        var res = SmartTextAnalyzer.Analyze(input);
        Assert.NotNull(res.InstantChip);
        Assert.Contains("₫", res.InstantChip!.Label);
        Assert.Contains("VND", res.InstantChip.CopyValue);
    }

    [Fact]
    public void Analyze_DetectsVndToUsdCurrencyChip()
    {
        var res = SmartTextAnalyzer.Analyze("500k");
        Assert.NotNull(res.InstantChip);
        Assert.StartsWith("≈ $", res.InstantChip!.Label);
    }

    [Fact]
    public void Analyze_DetectsMathChip()
    {
        var res = SmartTextAnalyzer.Analyze("(125,000 * 3) + 45,000");
        Assert.NotNull(res.InstantChip);
        Assert.Equal("= 420,000", res.InstantChip!.Label);
        Assert.Equal("420,000", res.InstantChip.CopyValue);
    }

    [Fact]
    public void Analyze_DetectsVietnameseAndEnglish()
    {
        Assert.True(SmartTextAnalyzer.Analyze("Xin chào mọi người trên Threads").IsVietnamese);
        Assert.False(SmartTextAnalyzer.Analyze("Hello everyone on Windows 11").IsVietnamese);
    }

    [Fact]
    public void Analyze_DetectsCodeSnippet()
    {
        var res = SmartTextAnalyzer.Analyze("const sum = (a, b) => { return a + b; };");
        Assert.True(res.LooksLikeCode);
    }

    [Theory]
    [InlineData("2.54cm", "1 in")]
    [InlineData("1 m", "3.28 ft")]
    [InlineData("5 km", "3.11 mi")]
    [InlineData("1 kg", "2.2 lbs")]
    [InlineData("100 g", "3.53 oz")]
    [InlineData("12.5 °C", "54.5 °F")]
    [InlineData("0°C", "32 °F")]
    [InlineData("-10 °C", "14 °F")]
    public void Analyze_ConvertsMetricUnitsToImperial(string input, string expected)
    {
        var res = SmartTextAnalyzer.Analyze(input);
        Assert.NotNull(res.InstantChip);
        Assert.Equal($"= {expected}", res.InstantChip!.Label);
        Assert.Equal(expected, res.InstantChip.CopyValue);
    }

    [Fact]
    public void Analyze_DetectsUnits()
    {
        var res = SmartTextAnalyzer.Analyze("10 inches");
        Assert.NotNull(res.InstantChip);
        Assert.Equal("= 25.4 cm", res.InstantChip!.Label);
    }
}
