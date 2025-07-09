using Mellow.Compilers.Patterns;
using Mellow.Compilers.Readers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Patterns
    {
        public class Integer : RepeatPattern
        {
            public Integer() : base(Digit) { }
        }

        public class Number : SequencePattern
        {
            public Number() : base(Repeat(Digit).Optional(), '.', Repeat(Digit)) { }
        }
        public class Character : SequencePattern
        {
            public Character() : base('\'', Any(Not('\'','\\'),Sequence('\\',Wildcard)), '\'') { }
        }

        public class  String : SequencePattern
        {
            public String() : base('"', Any(Not('"'), "\\\"").Repeat().Optional(), '"') { }
        }
    }
}
