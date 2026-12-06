using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Mellow.EcmaScript.Unicode;

/// <summary>Backtracking over ECMAScript terms with captures in original UTF-16 coordinates.</summary>
internal sealed class RegExpMatcher(RegExpMatcher.Term pattern, int captureCount, bool unicode)
{
    internal abstract record Term;
    internal sealed record Sequence(Term[] Terms) : Term;
    internal sealed record Choice(Term[] Alternatives) : Term;
    internal sealed record CharacterClass(RegExpCharacterSet Characters) : Term;
    internal sealed record Anchor(bool Beginning, RegExpCharacterSet? LineTerminators) : Term;
    internal sealed record Boundary(RegExpCharacterSet Word, bool Positive) : Term;
    internal sealed record Capture(int Number, Term Body) : Term;
    internal sealed record Assertion(Term Body, bool Backward, bool Positive) : Term;
    internal sealed record Reference(int[] Groups, bool IgnoreCase) : Term;
    internal sealed record Repeat(Term Body, int Minimum, int? Maximum, bool Lazy, int FirstCapture, int CaptureCount) : Term;

    private sealed record Frame(Term Term, Frame? Next);
    private sealed record SequenceTail(Sequence Sequence, int Index) : Term;
    private sealed record CaptureEnd(int Number, int Start) : Term;
    private sealed record RepeatStep(Repeat Repeat, int Count) : Term;
    private sealed record RepeatEnd(Repeat Repeat, int Count, int Start) : Term;

    internal readonly record struct Range(int Index, int Length);
    private readonly record struct State(int Position, Range?[] Captures, Frame? Pending);

    internal Range?[]? Match(string input, int start, bool sticky, string source, TimeSpan timeout)
    {
        long started = Stopwatch.GetTimestamp();
        int operations = 0;
        return new Session(input, unicode, CheckTimeout).Match(pattern, captureCount, start, sticky);

        void CheckTimeout()
        {
            if ((++operations & 255) == 0 && Stopwatch.GetElapsedTime(started) >= timeout)
                throw new RegexMatchTimeoutException(input, source, timeout);
        }
    }

    private sealed class Session(string input, bool unicode, Action checkTimeout)
    {
        internal Range?[]? Match(Term root, int captureCount, int start, bool sticky)
        {
            var captures = new Range?[captureCount];
            Frame pending = new(root, null);
            while (start <= input.Length)
            {
                checkTimeout();
                if (Run(new State(start, captures, pending), direction: 1) is { } match)
                {
                    match.Captures[0] = new Range(start, match.Position - start);
                    return match.Captures;
                }
                if (sticky || !TryRead(start, 1, out _, out start)) return null;
            }
            return null;
        }

        private State? Run(State state, int direction)
        {
            StackGuard.Check();
            Stack<State> backtrack = new();
            while (true)
            {
                checkTimeout();
                if (state.Pending is not { } frame) return state;
                state = state with { Pending = frame.Next };
                if (!Step(frame.Term, direction, ref state, backtrack) && !backtrack.TryPop(out state))
                    return null;
            }
        }

        private bool Step(Term term, int direction, ref State state, Stack<State> backtrack)
        {
            switch (term)
            {
                case Sequence sequence:
                    if (sequence.Terms.Length != 0)
                        Push(ref state, new SequenceTail(sequence, direction == 1 ? 0 : sequence.Terms.Length - 1));
                    return true;
                case SequenceTail tail:
                    int next = tail.Index + direction;
                    if ((uint)next < (uint)tail.Sequence.Terms.Length)
                        Push(ref state, new SequenceTail(tail.Sequence, next));
                    Push(ref state, tail.Sequence.Terms[tail.Index]);
                    return true;
                case Choice choice:
                    for (int index = choice.Alternatives.Length - 1; index > 0; index--)
                        backtrack.Push(state with { Pending = new Frame(choice.Alternatives[index], state.Pending) });
                    Push(ref state, choice.Alternatives[0]);
                    return true;
                case CharacterClass atom:
                    return MatchClass(atom.Characters, direction, ref state, backtrack);
                case Anchor anchor:
                    int at = state.Position;
                    return (anchor.Beginning ? at == 0 : at == input.Length) ||
                        anchor.LineTerminators is { } lines &&
                        TryRead(at, anchor.Beginning ? -1 : 1, out int line, out _) && lines.Contains(line);
                case Boundary boundary:
                    bool left = TryRead(state.Position, -1, out int before, out _) && boundary.Word.Contains(before);
                    bool right = TryRead(state.Position, 1, out int after, out _) && boundary.Word.Contains(after);
                    return (left != right) == boundary.Positive;
                case Capture capture:
                    Push(ref state, new CaptureEnd(capture.Number, state.Position));
                    Push(ref state, capture.Body);
                    return true;
                case CaptureEnd end:
                    Range?[] updated = (Range?[])state.Captures.Clone();
                    updated[end.Number] = new Range(Math.Min(end.Start, state.Position), Math.Abs(end.Start - state.Position));
                    state = state with { Captures = updated };
                    return true;
                case Assertion assertion:
                    State? result = Run(state with { Pending = new Frame(assertion.Body, null) }, assertion.Backward ? -1 : 1);
                    if (!assertion.Positive) return result is null;
                    if (result is not { } success) return false;
                    state = state with { Captures = success.Captures };
                    return true;
                case Reference reference:
                    return MatchReference(reference, direction, ref state);
                case Repeat repeat:
                    Push(ref state, new RepeatStep(repeat, 0));
                    return true;
                case RepeatStep step:
                    AdvanceRepeat(step.Repeat, step.Count, ref state, backtrack);
                    return true;
                case RepeatEnd end:
                    if (end.Count >= end.Repeat.Minimum && end.Start == state.Position) return false;
                    Push(ref state, new RepeatStep(end.Repeat, end.Count + 1));
                    return true;
                default:
                    throw new InvalidOperationException("Unknown regular expression term");
            }
        }

        private bool MatchClass(RegExpCharacterSet set, int direction, ref State state, Stack<State> backtrack)
        {
            int start = state.Position;
            if (!set.HasStrings)
            {
                if (!TryRead(start, direction, out int code, out int end) || !set.Contains(code)) return false;
                state = state with { Position = end };
                return true;
            }

            int[] ends = ClassEnds(set, start, direction).ToArray();
            if (ends.Length == 0) return false;
            for (int index = ends.Length - 1; index > 0; index--)
                backtrack.Push(state with { Position = ends[index] });
            state = state with { Position = ends[0] };
            return true;
        }

        private IEnumerable<int> ClassEnds(RegExpCharacterSet set, int start, int direction)
        {
            foreach (int[] candidate in set.StringAlternatives)
            {
                checkTimeout();
                int position = start;
                int index = direction == 1 ? 0 : candidate.Length - 1;
                while ((uint)index < (uint)candidate.Length &&
                    TryRead(position, direction, out int code, out int next) &&
                    (set.FoldedStrings ? RegExpUnicodeData.Canonicalize(code) : code) == candidate[index])
                {
                    checkTimeout();
                    position = next;
                    index += direction;
                }
                if (index == candidate.Length || index == -1) yield return position;
            }
            if (TryRead(start, direction, out int character, out int end) && set.Contains(character)) yield return end;
            if (set.CanMatchEmpty) yield return start;
        }

        private bool MatchReference(Reference reference, int direction, ref State state)
        {
            foreach (int group in reference.Groups)
            {
                if (state.Captures[group] is not { } capture) continue;
                int from = direction == 1 ? capture.Index : capture.Index + capture.Length;
                int limit = direction == 1 ? capture.Index + capture.Length : capture.Index;
                int position = state.Position;
                while (from != limit)
                {
                    checkTimeout();
                    if (!TryRead(from, direction, out int expected, out from) ||
                        !TryRead(position, direction, out int actual, out position) ||
                        Canonicalize(expected, reference.IgnoreCase) != Canonicalize(actual, reference.IgnoreCase))
                        return false;
                }
                state = state with { Position = position };
                break;
            }
            return true;
        }

        private int Canonicalize(int code, bool ignoreCase) => !ignoreCase ? code
            : unicode ? RegExpUnicodeData.Canonicalize(code) : RegExpCharacterSet.CanonicalizeLegacy(code);

        private bool TryRead(int position, int direction, out int code, out int end)
        {
            int index = direction == 1 ? position : position - 1;
            if ((uint)index >= (uint)input.Length)
            {
                end = position;
                code = 0;
                return false;
            }
            int pair = direction == 1 ? index : index - 1;
            if (unicode && pair >= 0 && char.IsSurrogatePair(input, pair))
            {
                code = char.ConvertToUtf32(input, pair);
                end = position + 2 * direction;
            }
            else
            {
                code = input[index];
                end = position + direction;
            }
            return true;
        }

        private static void AdvanceRepeat(Repeat repeat, int count, ref State state, Stack<State> backtrack)
        {
            if (count == repeat.Maximum) return;
            Range?[] captures = state.Captures;
            if (repeat.CaptureCount != 0)
            {
                captures = (Range?[])captures.Clone();
                Array.Clear(captures, repeat.FirstCapture, repeat.CaptureCount);
            }
            Frame end = new(new RepeatEnd(repeat, count, state.Position), state.Pending);
            State body = state with { Captures = captures, Pending = new Frame(repeat.Body, end) };
            if (count < repeat.Minimum) state = body;
            else if (repeat.Lazy) backtrack.Push(body);
            else
            {
                backtrack.Push(state);
                state = body;
            }
        }

        private static void Push(ref State state, Term term) => state = state with { Pending = new Frame(term, state.Pending) };
    }
}
