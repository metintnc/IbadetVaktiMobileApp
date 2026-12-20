using System.Text;

namespace hadis.Helpers
{
    /// <summary>
    /// Arama kutularında aksan ve büyük/küçük harf farkını yok sayar: "fatiha" → "Fâtiha",
    /// "ihlas" → "İhlâs", "muminun" → "Mü'minûn" bulunur. Cihaz diline bağlı değildir.
    /// </summary>
    internal static class TurkishSearch
    {
        public static string Normalize(string? text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            var builder = new StringBuilder(text.Length);
            foreach (var ch in text)
            {
                switch (ch)
                {
                    case '\'': case '’': case '‘': case 'ʿ': case 'ʾ': case '`':
                        continue; // Ayn/hemze işaretleri aramada engel olmasın
                    case 'İ': case 'I': case 'ı': case 'î': case 'Î':
                        builder.Append('i'); break;
                    case 'â': case 'Â':
                        builder.Append('a'); break;
                    case 'û': case 'Û': case 'ü': case 'Ü':
                        builder.Append('u'); break;
                    case 'ş': case 'Ş':
                        builder.Append('s'); break;
                    case 'ğ': case 'Ğ':
                        builder.Append('g'); break;
                    case 'ö': case 'Ö': case 'ô': case 'Ô':
                        builder.Append('o'); break;
                    case 'ç': case 'Ç':
                        builder.Append('c'); break;
                    case 'ê': case 'Ê':
                        builder.Append('e'); break;
                    default:
                        builder.Append(char.ToLowerInvariant(ch)); break;
                }
            }
            return builder.ToString();
        }

        /// <summary>Metin, normalleştirilmiş arama ifadesini içeriyor mu?</summary>
        public static bool Contains(string? text, string normalizedQuery) =>
            Normalize(text).Contains(normalizedQuery, StringComparison.Ordinal);
    }
}
