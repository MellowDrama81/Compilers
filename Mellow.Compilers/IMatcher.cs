using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public interface IMatcher
    {
        bool Valid { get; }
        bool Complete { get; }
        void Write(MatcherGeneration generation, Token token);
        object Read();
    }
}
