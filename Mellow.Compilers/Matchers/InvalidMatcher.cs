using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public class InvalidMatcher : IMatcher, IEquatable<InvalidMatcher>
    {
        private InvalidMatcher() { }
        public bool Complete => false;
        public bool Valid => false;
        public IMatcher Write(char character) => InvalidMatcher.Instance;

        public bool Equals(InvalidMatcher? other) => other is not null;

        public override bool Equals(object? obj) => obj is InvalidMatcher;
        public override int GetHashCode() => -1;
        public bool Equals(IMatcher? other) => other is InvalidMatcher;

        public static InvalidMatcher Instance { get; } = new InvalidMatcher();
    }
}
