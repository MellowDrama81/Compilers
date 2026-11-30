using System.Globalization;
using System.Text;

namespace Mellow.Script.Constants
{
    public static class StringExtensions
    {
        /// <summary>
        /// Resolves the escape sequences in a string or character literal: <c>\n</c>, <c>\r</c>, <c>\t</c>, <c>\b</c>,
        /// <c>\f</c>, <c>\v</c>, <c>\0</c>, <c>\uXXXX</c>, and a backslash before any other character (such as <c>\"</c>,
        /// <c>\'</c> or <c>\\</c>), which stands for that character.
        /// </summary>
        public static string Unescape(this string source)
        {
            StringBuilder builder = new StringBuilder(source.Length);
            for (int index = 0; index < source.Length; index++)
            {
                if (source[index] != '\\' || index + 1 == source.Length)
                {
                    // A trailing backslash is kept as is rather than failing.
                    builder.Append(source[index]);
                    continue;
                }

                char escaped = source[++index];
                switch (escaped)
                {
                    case 'n': builder.Append('\n'); break;
                    case 'r': builder.Append('\r'); break;
                    case 't': builder.Append('\t'); break;
                    case 'b': builder.Append('\b'); break;
                    case 'f': builder.Append('\f'); break;
                    case 'v': builder.Append('\v'); break;
                    case '0': builder.Append('\0'); break;
                    case 'u' when index + 4 < source.Length
                        && int.TryParse(source.AsSpan(index + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code):
                        builder.Append((char)code);
                        index += 4;
                        break;
                    default: builder.Append(escaped); break;
                }
            }
            return builder.ToString();
        }
    }
}
