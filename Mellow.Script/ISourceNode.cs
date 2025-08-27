using Mellow.Compilers.Patterns;
using Mellow.Compilers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public interface ISourceNode : IIgnore<WhitespacePattern>
    {
    }
}
