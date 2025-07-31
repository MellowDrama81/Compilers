using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public class CompleteMatcher : IMatcher, IEquatable<CompleteMatcher>
    {
        private CompleteMatcher() { }
        public bool Complete => true;
        public bool Valid => true;
        

        public IMatcher Write(char character) => InvalidMatcher.Instance;

        public static CompleteMatcher Instance { get; } = new CompleteMatcher();
        public bool Equals(CompleteMatcher? other) => other is CompleteMatcher;

        public override bool Equals(object? obj) => obj is CompleteMatcher;

        public override int GetHashCode() => 1;

        public bool Equals(IMatcher? other) => other is CompleteMatcher;
    }
}
