using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.External
{
    public class CharacterPrototype
    {
        private CharacterPrototype() { }
        public static CharacterPrototype Instance { get; } = new CharacterPrototype();
    }
}
