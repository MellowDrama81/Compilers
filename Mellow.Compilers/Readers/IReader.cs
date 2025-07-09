using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Readers
{
    public interface IReader
    {
        bool Valid { get; }
        bool Complete { get; }
        void Write(char value);
    }
}
