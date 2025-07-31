using Mellow.Compilers.Parsers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public interface IMatcher : IEquatable<IMatcher>
    {
        bool Complete { get; }
        bool Valid { get; }
        IMatcher Write(char character);
    }
}
