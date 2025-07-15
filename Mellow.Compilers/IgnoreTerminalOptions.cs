using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    [Flags]
    public enum IgnoreTerminalOptions
    {
        None = 0,
        Before = 1,
        Between = 2,
        After = 4,
        All = 7
    }
}
