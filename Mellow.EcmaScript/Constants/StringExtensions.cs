using System.Globalization;
using System.Text;

namespace Mellow.EcmaScript.Constants
{
    public static class StringExtensions
    {
        /// <summary>
        /// Resolves the escape sequences in a string or template literal: <c>\n</c>, <c>\r</c>, <c>\t</c>, <c>\b</c>,
        /// <c>\f</c>, <c>\v</c>, <c>\0</c>, <c>\xHH</c>, <c>\uXXXX</c>, <c>\u{X...}</c> (any code point, such as
        /// <c>\u{1F600}</c>), and a backslash before any other character (such as <c>\"</c>,
        /// <c>\'</c> or <c>\\</c>), which stands for that character. A backslash before a line break removes both, as in
        /// JavaScript, so a long literal can be continued on the next line.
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
                    // A backslash at the end of a line continues the text on the next line, without a line break.
                    case '\n': break;
                    case '\r':
                        if (index + 1 < source.Length && source[index + 1] == '\n') index++;
                        break;
                    case 'u' when index + 4 < source.Length
                        && int.TryParse(source.AsSpan(index + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code):
                        builder.Append((char)code);
                        index += 4;
                        break;
                    case 'u' when index + 1 < source.Length && source[index + 1] == '{' && source.IndexOf('}', index + 2) is int close and > 0
                        && int.TryParse(source.AsSpan(index + 2, close - index - 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int point)
                        && point <= 0x10FFFF:
                        builder.Append(char.ConvertFromUtf32(point));
                        index = close;
                        break;
                    case 'x' when index + 2 < source.Length
                        && int.TryParse(source.AsSpan(index + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int hex):
                        builder.Append((char)hex);
                        index += 2;
                        break;
                    default: builder.Append(escaped); break;
                }
            }
            return builder.ToString();
        }
    }
}
