using System.Globalization;
using System.Text.RegularExpressions;

namespace SnapPill.Core;

public static partial class SmartTextAnalyzer
{
    // Reference exchange rates to VND (offline instant conversion, zero API needed)
    private static readonly Dictionary<string, double> RatesToVnd = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USD"] = 25450,
        ["$"] = 25450,
        ["EUR"] = 27500,
        ["€"] = 27500,
        ["GBP"] = 32200,
        ["£"] = 32200,
        ["JPY"] = 165,
        ["¥"] = 165,
        ["KRW"] = 18.2,
        ["₩"] = 18.2,
        ["CNY"] = 3520,
        ["RMB"] = 3520,
        ["SGD"] = 19000,
        ["AUD"] = 16500
    };

    private const string VietnameseDiacritics =
        "ăâđêôơưàáảãạằắẳẵặầấẩẫậèéẻẽẹềếểễệìíỉĩịòóỏõọồốổỗộờớởỡợùúủũụừứửữựỳýỷỹỵ" +
        "ĂÂĐÊÔƠƯÀÁẢÃẠẰẮẲẴẶẦẤẨẪẬÈÉẺẼẸỀẾỂỄỆÌÍỈĨỊÒÓỎÕỌỒỐỔỖỘỜỚỞỠỢÙÚỦŨỤỪỨỬỮỰỲÝỶỸỴ";

    public static SmartAnalysisResult Analyze(string rawText)
    {
        string trimmed = rawText.Trim();
        string clean = CollapseWhitespace(trimmed);

        var (isUrl, normalizedUrl) = DetectUrl(trimmed);
        bool isEmail = !isUrl && EmailRegex().IsMatch(trimmed);
        bool isVi = DetectVietnamese(trimmed);
        bool looksLikeCode = DetectCode(trimmed);

        SmartChipInfo? chip = TryDetectColor(trimmed)
                              ?? TryDetectCurrency(trimmed)
                              ?? TryDetectUnit(trimmed)
                              ?? TryDetectMath(trimmed);

        return new SmartAnalysisResult
        {
            OriginalText = rawText,
            CleanText = clean,
            IsUrl = isUrl,
            NormalizedUrl = normalizedUrl,
            IsEmail = isEmail,
            IsVietnamese = isVi,
            LooksLikeCode = looksLikeCode,
            InstantChip = chip
        };
    }

    public static string CollapseWhitespace(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        string normalizedLines = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalizedLines.Split('\n').Select(l => MultiSpaceRegex().Replace(l.Trim(), " "));
        return string.Join(Environment.NewLine, lines).Trim();
    }

    private static (bool IsUrl, string? NormalizedUrl) DetectUrl(string text)
    {
        if (text.Contains(' ') || text.Contains('\n') || text.Length > 2048)
            return (false, null);

        if (Uri.TryCreate(text, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return (true, uri.AbsoluteUri);
        }

        if (BareDomainRegex().IsMatch(text))
        {
            return (true, "https://" + text);
        }

        return (false, null);
    }

    private static bool DetectVietnamese(string text)
    {
        int viChars = 0;
        int letters = 0;
        foreach (char c in text)
        {
            if (char.IsLetter(c))
            {
                letters++;
                if (VietnameseDiacritics.Contains(c))
                    viChars++;
            }
        }
        return viChars >= 2 || (letters > 0 && letters <= 12 && viChars >= 1);
    }

    private static bool DetectCode(string text)
    {
        if (text.Length < 10) return false;
        int hits = 0;
        if (text.Contains("=>") || text.Contains("->") || text.Contains("==")) hits++;
        if (text.Contains('{') && text.Contains('}')) hits++;
        if (text.Contains("();") || text.Contains("const ") || text.Contains("def ") ||
            text.Contains("function ") || text.Contains("public ") || text.Contains("import ")) hits++;
        if (text.Contains("</") && text.Contains('>')) hits++;
        return hits >= 2;
    }

    private static SmartChipInfo? TryDetectColor(string text)
    {
        var hexMatch = HexColorRegex().Match(text);
        if (hexMatch.Success)
        {
            string hex = hexMatch.Groups[1].Value.ToUpperInvariant();
            if (hex.Length == 3)
            {
                hex = $"{hex[0]}{hex[0]}{hex[1]}{hex[1]}{hex[2]}{hex[2]}";
            }
            int r = Convert.ToInt32(hex[0..2], 16);
            int g = Convert.ToInt32(hex[2..4], 16);
            int b = Convert.ToInt32(hex[4..6], 16);
            string rgb = $"rgb({r}, {g}, {b})";
            return new SmartChipInfo($"#{hex} · {rgb}", rgb, $"#{hex}", "Click to copy RGB");
        }

        var rgbMatch = RgbColorRegex().Match(text);
        if (rgbMatch.Success)
        {
            int r = int.Parse(rgbMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            int g = int.Parse(rgbMatch.Groups[2].Value, CultureInfo.InvariantCulture);
            int b = int.Parse(rgbMatch.Groups[3].Value, CultureInfo.InvariantCulture);
            if (r <= 255 && g <= 255 && b <= 255)
            {
                string hex = $"#{r:X2}{g:X2}{b:X2}";
                return new SmartChipInfo(hex, hex, hex, "Click to copy HEX");
            }
        }

        return null;
    }

    private static SmartChipInfo? TryDetectCurrency(string text)
    {
        if (text.Length > 40) return null;

        // Pattern 1: $29.99 or €19 or ¥5000
        var prefix = CurrencyPrefixRegex().Match(text);
        if (prefix.Success && RatesToVnd.TryGetValue(prefix.Groups[1].Value, out double rate1))
        {
            if (TryParseAmount(prefix.Groups[2].Value, out double amount))
            {
                return BuildVndChip(amount * rate1);
            }
        }

        // Pattern 2: 249 USD or 5,000 JPY
        var suffix = CurrencySuffixRegex().Match(text);
        if (suffix.Success && RatesToVnd.TryGetValue(suffix.Groups[2].Value, out double rate2))
        {
            if (TryParseAmount(suffix.Groups[1].Value, out double amount))
            {
                return BuildVndChip(amount * rate2);
            }
        }

        // Pattern 3: VND to USD (e.g., 500,000 VND or 500k vnd or 1.5tr)
        var vndMatch = VndRegex().Match(text);
        if (vndMatch.Success && TryParseAmount(vndMatch.Groups[1].Value, out double vndVal))
        {
            string unit = vndMatch.Groups[2].Value.ToLowerInvariant();
            if (unit is "k") vndVal *= 1_000;
            else if (unit is "tr" or "triệu") vndVal *= 1_000_000;

            double usd = vndVal / RatesToVnd["USD"];
            string formatted = $"≈ ${usd:N2}";
            return new SmartChipInfo(formatted, $"${usd:N2}", null, "Approximate USD (click to copy)");
        }

        return null;
    }

    private static SmartChipInfo BuildVndChip(double vnd)
    {
        string copyVal = $"{Math.Round(vnd):N0} VND";
        string label = vnd >= 1_000_000
            ? $"≈ {Math.Round(vnd):N0} ₫"
            : $"≈ {Math.Round(vnd):N0} ₫";
        return new SmartChipInfo(label, copyVal, null, "Approximate VND (click to copy)");
    }

    private static SmartChipInfo? TryDetectUnit(string text)
    {
        if (text.Length > 32) return null;
        var temperature = TemperatureRegex().Match(text);
        if (temperature.Success && double.TryParse(temperature.Groups[1].Value,
                NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double degrees))
        {
            string converted = temperature.Groups[2].Value.Equals("°C", StringComparison.OrdinalIgnoreCase)
                ? $"{degrees * 9 / 5 + 32:0.#} °F"
                : $"{(degrees - 32) * 5 / 9:0.#} °C";
            return new SmartChipInfo($"= {converted}", converted);
        }

        var m = UnitRegex().Match(text);
        if (!m.Success || !TryParseAmount(m.Groups[1].Value, out double val))
            return null;

        string unit = m.Groups[2].Value.ToLowerInvariant();
        return unit switch
        {
            "inch" or "inches" or "in" => new SmartChipInfo($"= {val * 2.54:0.##} cm", $"{val * 2.54:0.##} cm"),
            "ft" or "feet" => new SmartChipInfo($"= {val * 0.3048:0.##} m", $"{val * 0.3048:0.##} m"),
            "mi" or "miles" or "mile" => new SmartChipInfo($"= {val * 1.60934:0.##} km", $"{val * 1.60934:0.##} km"),
            "lb" or "lbs" => new SmartChipInfo($"= {val * 0.453592:0.##} kg", $"{val * 0.453592:0.##} kg"),
            "oz" => new SmartChipInfo($"= {val * 28.3495:0.##} g", $"{val * 28.3495:0.##} g"),
            "cm" => new SmartChipInfo($"= {val / 2.54:0.##} in", $"{val / 2.54:0.##} in"),
            "m" => new SmartChipInfo($"= {val / 0.3048:0.##} ft", $"{val / 0.3048:0.##} ft"),
            "km" => new SmartChipInfo($"= {val / 1.60934:0.##} mi", $"{val / 1.60934:0.##} mi"),
            "kg" => new SmartChipInfo($"= {val / 0.453592:0.##} lbs", $"{val / 0.453592:0.##} lbs"),
            "g" => new SmartChipInfo($"= {val / 28.3495:0.##} oz", $"{val / 28.3495:0.##} oz"),
            _ => null
        };
    }

    private static SmartChipInfo? TryDetectMath(string text)
    {
        if (MathEvaluator.TryEvaluate(text, out double val))
        {
            string formatted = MathEvaluator.FormatNumber(val);
            return new SmartChipInfo($"= {formatted}", formatted, null, "Click to copy result");
        }
        return null;
    }

    private static bool TryParseAmount(string raw, out double amount)
    {
        string normalized = raw.Replace(",", "").Replace(" ", "");
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out amount) && amount > 0;
    }

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"^(?:www\.)?[a-zA-Z0-9-]{2,}\.(?:com|net|org|io|dev|app|vn|ai|me|co|edu|gov)(?:/[^\s]*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex BareDomainRegex();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")]
    private static partial Regex HexColorRegex();

    [GeneratedRegex(@"^rgb\(\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})\s*\)$", RegexOptions.IgnoreCase)]
    private static partial Regex RgbColorRegex();

    [GeneratedRegex(@"^([$€£¥₩])\s*([0-9][0-9,]*(?:\.[0-9]+)?)$")]
    private static partial Regex CurrencyPrefixRegex();

    [GeneratedRegex(@"^([0-9][0-9,]*(?:\.[0-9]+)?)\s*(USD|EUR|GBP|JPY|KRW|CNY|RMB|SGD|AUD|[$€£¥₩])$", RegexOptions.IgnoreCase)]
    private static partial Regex CurrencySuffixRegex();

    [GeneratedRegex(@"^([0-9][0-9,]*(?:\.[0-9]+)?)\s*(vnd|vnđ|đ|k|tr|triệu)$", RegexOptions.IgnoreCase)]
    private static partial Regex VndRegex();

    [GeneratedRegex(@"^([+-]?[0-9][0-9,]*(?:\.[0-9]+)?)\s*(°[cf])$", RegexOptions.IgnoreCase)]
    private static partial Regex TemperatureRegex();

    [GeneratedRegex(@"^([0-9][0-9,]*(?:\.[0-9]+)?)\s*(inches|inch|in|feet|ft|miles|mile|mi|lbs|lb|oz|cm|m|km|kg|g)$", RegexOptions.IgnoreCase)]
    private static partial Regex UnitRegex();
}
