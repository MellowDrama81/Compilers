using Mellow.Compilers.Patterns;
using Mellow.Compilers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript
{
    /// <summary>Every syntax node: whitespace and comments may appear between any two of its tokens.</summary>
    public interface ISourceNode : IIgnore<Patterns.Gap>
    {
    }
}
