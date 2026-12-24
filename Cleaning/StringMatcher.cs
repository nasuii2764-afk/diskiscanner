using System.Text;

namespace ZZZScannerNext.Cleaning;

public static class StringMatcher
{
    public static string SimplifyChinese(string text, bool keepChineseAndDigits = false)
    {
        text ??= string.Empty;
        // Normalize Hangul compatibility jamo and compose them into syllables.
        text = NormalizeHangul(text);

        if (!keepChineseAndDigits)
        {
            return text.Trim();
        }

        // Keep Latin letters too: the Korean HP stat uses "HP".
        // The parameter name is kept for call-site compatibility.
        return string.Concat(text.Where(c => char.IsLetter(c) || char.IsDigit(c))).Trim();
    }

    public static string Compact(string text) => NormalizeForDistance(text);

    public static MatchResult BestMatch(IEnumerable<string> candidates, string text, float factor = 0.45f, bool requireUnique = false)
    {
        var normalizedText = NormalizeForDistance(text);
        var best = text;
        var tied = false;
        var bestDistance = normalizedText.Length == 0 ? int.MaxValue : normalizedText.Length;

        foreach (var candidate in candidates.Where(c => !string.IsNullOrWhiteSpace(c)))
        {
            var normalizedCandidate = NormalizeForDistance(candidate);
            var distance = LevenshteinDistance(normalizedText, normalizedCandidate);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
                tied = false;
            }
            else if (distance == bestDistance && candidate != best) tied = true;
        }

        if (requireUnique && tied) throw new InvalidDataException($"스탯 이름이 여러 개 일치합니다: {text}.");
        var maxLength = Math.Max(NormalizeForDistance(best).Length, normalizedText.Length);
        var score = maxLength == 0 ? 1f : 1f - (float)bestDistance / maxLength;
        return score >= factor ? new MatchResult(best, score) : new MatchResult(text, score);
    }

    public static string NumericToken(string text)
    {
        text = text.Replace('％', '%').Replace('O', '0').Replace('o', '0');
        return string.Concat(text.Where(c => char.IsDigit(c) || c is '.' or '%' or '-' or '+'));
    }

    private static string NormalizeHangul(string text)
    {
        // FormKC turns compatibility jamo (ㄱ, ㅏ, ...) into conjoining jamo.
        // FormC then composes jamo sequences into complete Hangul syllables.
        return text.Normalize(NormalizationForm.FormKC).Normalize(NormalizationForm.FormC);
    }

    private static string NormalizeForDistance(string text)
    {
        text ??= string.Empty;
        text = text.Replace("％", "%", StringComparison.Ordinal)
            .Replace("+", string.Empty, StringComparison.Ordinal);
        var compact = string.Concat(text.Where(c => !char.IsWhiteSpace(c))).Trim();
        // Decompose Hangul syllables into jamo so one syllable OCR error
        // does not count as a whole-character substitution.
        return NormalizeHangul(compact).Normalize(NormalizationForm.FormD);
    }

    private static int LevenshteinDistance(string source, string target)
    {
        var n = source.Length;
        var m = target.Length;
        var d = new int[n + 1, m + 1];

        if (n == 0)
        {
            return m;
        }

        if (m == 0)
        {
            return n;
        }

        for (var i = 0; i <= n; d[i, 0] = i++)
        {
        }

        for (var j = 0; j <= m; d[0, j] = j++)
        {
        }

        for (var i = 1; i <= n; i++)
        {
            for (var j = 1; j <= m; j++)
            {
                var cost = target[j - 1] == source[i - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
            }
        }

        return d[n, m];
    }
}

public readonly record struct MatchResult(string Text, float Score);
