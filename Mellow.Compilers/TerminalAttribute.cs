using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    [AttributeUsage(AttributeTargets.Parameter, AllowMultiple = true)]
    public class TerminalAttribute : Attribute
    {
        string[] terminals;

        public TerminalAttribute(params string[] terminals)
        {
            this.terminals = terminals;
        }

        public IEnumerable<string> Terminals
        {
            get
            {
                foreach(string terminal in terminals)
                    yield return terminal;
            }
        }
    }
}
