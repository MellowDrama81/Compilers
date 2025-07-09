using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Constants
{
    public static class StringExtensions
    {
        public static string Unescape(this string source)
        {
            int index = 0;
            StringBuilder builder = new StringBuilder();

            while (index < source.Length)
            {
                if (source[index] == '\\')
                {
                    index++;

                    switch (source[index])
                    {
                        case '0':
                            break;
                        case 'r':
                            builder.Append('\n');
                            break;
                        case 'n':
                            builder.Append('\n');
                            break;
                        case 't':
                            builder.Append('\t');
                            break;
                        case 'f':
                            builder.Append('\f');
                            break;
                        case 'v':
                            builder.Append('\v');
                            break;
                        default:
                            builder.Append(source[index]);
                            break;
                    }                    
                }
                else
                {
                    builder.Append(source[index]);
                }

                index++;
            }

            return builder.ToString();
        }
    }
}
