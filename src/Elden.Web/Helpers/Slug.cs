using System.Globalization;
using System.Text;

namespace Elden.Web.Helpers;

/// <summary>Türkçe karakterleri doğru çeviren slug üretici: /ilan/{slug}-{id} rotası için.</summary>
public static class Slug
{
    private static readonly Dictionary<char, string> TurkishMap = new()
    {
        ['ı'] = "i", ['İ'] = "i", ['ğ'] = "g", ['Ğ'] = "g", ['ş'] = "s", ['Ş'] = "s",
        ['ö'] = "o", ['Ö'] = "o", ['ü'] = "u", ['Ü'] = "u", ['ç'] = "c", ['Ç'] = "c"
    };

    public static string From(string value, int maxLength = 80)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "ilan";
        }

        var builder = new StringBuilder(value.Length);

        foreach (var ch in value)
        {
            if (TurkishMap.TryGetValue(ch, out var replacement))
            {
                builder.Append(replacement);
            }
            else if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToLowerInvariant(ch));
            }
            else
            {
                builder.Append('-');
            }
        }

        // Aksanlı latin harfleri (é, ñ) taban harfe indir.
        var normalized = builder.ToString().Normalize(NormalizationForm.FormD);
        var ascii = new StringBuilder(normalized.Length);

        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                ascii.Append(ch);
            }
        }

        var slug = ascii.ToString().Normalize(NormalizationForm.FormC);

        while (slug.Contains("--", StringComparison.Ordinal))
        {
            slug = slug.Replace("--", "-", StringComparison.Ordinal);
        }

        slug = slug.Trim('-');

        if (slug.Length > maxLength)
        {
            slug = slug[..maxLength].TrimEnd('-');
        }

        return slug.Length == 0 ? "ilan" : slug;
    }
}
