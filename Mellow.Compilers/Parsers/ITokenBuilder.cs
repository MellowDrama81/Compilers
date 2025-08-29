using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public interface ITokenBuilder
    {
        Token Build(int index, string value);
    }
}
