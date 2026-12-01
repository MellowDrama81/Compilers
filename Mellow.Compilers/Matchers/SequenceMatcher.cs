using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public class SequenceMatcher : IMatcher, IEquatable<SequenceMatcher>
    {
        private SequenceMatcher(IMatcher head, IMatcher tail)
        {
            Head = head;
            Tail = tail;
        }

        public IMatcher Head { get; }
        public IMatcher Tail { get; }

        public bool Complete => false;
        public bool Valid => true;

        public IMatcher Write(char character)
        {
            return SequenceMatcher.Create(Head.Write(character),Tail);
        }

        public static IMatcher Create(IMatcher head, IMatcher tail) 
        {
            if (head is InvalidMatcher || tail is InvalidMatcher) return InvalidMatcher.Instance;
            if (head is CompleteMatcher) return tail;
            if (tail is CompleteMatcher) return head;

            while(head is SequenceMatcher sequenceMatcher)
            {
                head = sequenceMatcher.Head;
                tail = SequenceMatcher.Create(sequenceMatcher.Tail, tail);
            }

            if(head is OptionalMatcher optionalHead)
            {
                head = optionalHead.Matcher;
                if (tail is OptionalMatcher optionalTail)
                {
                    tail = optionalTail.Matcher;

                    return OptionalMatcher.Create(AnyMatcher.Create(head, tail, new SequenceMatcher(head, tail)));
                }
                else
                {
                    return AnyMatcher.Create(tail, new SequenceMatcher(head, tail));
                }
            }
            else if(tail is OptionalMatcher optionalTail)
            {
                return AnyMatcher.Create(head, new SequenceMatcher(head, tail));
            }
            else
            {
                return new SequenceMatcher(head, tail);
            }
        }

        public bool Equals(SequenceMatcher? other) =>
            ReferenceEquals(this, other) ||
            other is not null && GetHashCode() == other.GetHashCode() && Head.Equals(other.Head) && Tail.Equals(other.Tail);

        public override bool Equals(object? obj) => Equals(obj as SequenceMatcher);

        // Worked out once: a literal is a chain of sequences, so the hash would otherwise walk the whole chain each time.
        private int? hashCode;

        public override int GetHashCode() => hashCode ??= HashCode.Combine(Head, Tail);

        public bool Equals(IMatcher? other) => Equals(other as SequenceMatcher);
    }
}
