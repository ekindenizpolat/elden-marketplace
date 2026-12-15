using System.Globalization;
using System.Text;

namespace Elden.Web.Helpers;

/// <summary>Arama metnini Türkçe karakterlere ve küçük yazım hatalarına dayanıklı işler.</summary>
public static class SearchText
{
    private static readonly char[] TokenTrim = ['.', ',', ':', ';', '!', '?', '(', ')', '[', ']', '"', '\''];

    public static IReadOnlyList<string> Tokens(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(token => token.Trim(TokenTrim))
                .Where(token => token.Length > 0)
                .Take(10)
                .ToList();

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);

        foreach (var character in value.ToLower(CultureInfo.GetCultureInfo("tr-TR")).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character))
            {
                // Aramada klavyedeki i/ı farkı sonuçları kaybettirmesin.
                builder.Append(character == 'ı' ? 'i' : character);
            }
        }

        return builder.ToString();
    }

    public static int Distance(string left, string right)
    {
        left = Normalize(left);
        right = Normalize(right);

        if (left.Length == 0)
        {
            return right.Length;
        }

        if (right.Length == 0)
        {
            return left.Length;
        }

        var previous = Enumerable.Range(0, right.Length + 1).ToArray();
        var current = new int[right.Length + 1];

        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;

            for (var j = 1; j <= right.Length; j++)
            {
                var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }

    /// <summary>Yeterince yakın tek bir katalog kelimesi varsa yazımı düzeltir.</summary>
    public static string CorrectToken(string token, IReadOnlyCollection<string> vocabulary)
    {
        var normalized = Normalize(token);

        if (normalized.Length < 4 || normalized.Any(char.IsDigit))
        {
            return token;
        }

        var exact = vocabulary.FirstOrDefault(candidate => Normalize(candidate) == normalized);

        if (exact is not null)
        {
            return exact;
        }

        var allowed = normalized.Length >= 6 ? 2 : 1;
        var closest = vocabulary
            .Select(candidate => new { Value = candidate, Normalized = Normalize(candidate) })
            .Where(candidate => Math.Abs(candidate.Normalized.Length - normalized.Length) <= allowed)
            .Select(candidate => new { candidate.Value, Distance = Distance(normalized, candidate.Normalized) })
            .Where(candidate => candidate.Distance <= allowed)
            .OrderBy(candidate => candidate.Distance)
            .ThenBy(candidate => candidate.Value.Length)
            .Take(2)
            .ToList();

        // Aynı uzaklıkta iki farklı aday varsa keyfî düzeltme yapma.
        return closest.Count == 1
               || (closest.Count > 1 && closest[0].Distance < closest[1].Distance)
            ? closest[0].Value
            : token;
    }
}
