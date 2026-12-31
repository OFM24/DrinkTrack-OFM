using System.Globalization;
using System.Text;

namespace DrinkTrack.Domain.Common;

public static class Text
{
    public static string Required(string? value, int max, string field)
    {
        value = value?.Trim() ?? "";
        if (value.Length == 0)
            throw new DomainException($"{field} es obligatorio.");
        return value.Length <= max ? value : throw new DomainException($"{field} admite hasta {max} caracteres.");
    }

    public static string? Optional(string? value, int max, string field) =>
        string.IsNullOrWhiteSpace(value) ? null : Required(value, max, field);

    /// <summary>Para comparar nombres: sin mayúsculas, tildes, signos ni espacios de más. «Bar  Pepé» y «bar pepe» son el mismo.</summary>
    public static string Normalize(string value)
    {
        var text = new StringBuilder();
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c))
                text.Append(char.ToLowerInvariant(c));
            else if (
                CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark
                && c is not ('\'' or '’' or '.')
                && text.Length > 0
                && text[^1] != ' '
            )
                text.Append(' ');
        }
        return text.ToString().TrimEnd();
    }
}
