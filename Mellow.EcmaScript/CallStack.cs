using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// The script calls in progress on this thread, with where each was made, so an error can record a stack trace
    /// (<c>error.stack</c>) when it's created.
    /// </summary>
    /// <remarks>
    /// <para>A call pushes a frame before it starts and pops it when it returns. If it throws, the frame is left, and
    /// whatever catches the exception (a <c>try</c>, a promise, the end of the program) trims the stack back to where it
    /// was. That keeps ordinary calls cheap: no <c>try</c>/<c>finally</c> on every call, whose bigger stack frame would
    /// also limit how deep scripts can recurse.</para>
    /// <para>Positions come from the tokens of call sites. An error raised by the interpreter itself (reading a property
    /// of <c>null</c>, say) only knows which function it was in, not where.</para>
    /// </remarks>
    public static class CallStack
    {
        [ThreadStatic]
        private static Frames? frames;

        /// <summary>A plain array and count: cheaper per call than a list's Add and RemoveRange.</summary>
        private sealed class Frames
        {
            public Frame[] Items = new Frame[64];
            public int Count;
        }

        /// <summary>A call in progress: what was called, and the <c>(</c> (or <c>new</c>) of the call.</summary>
        internal readonly record struct Frame(IValue Callee, Token? Site);

        /// <summary>How many calls are in progress, to trim back to with <see cref="TrimTo"/> after catching an exception.</summary>
        internal static int Depth => frames?.Count ?? 0;

        /// <summary>Records a call starting, giving the depth to return to when it ends.</summary>
        internal static int Enter(IValue callee, Token? site)
        {
            Frames stack = frames ??= new Frames();
            if (stack.Count == stack.Items.Length) Array.Resize(ref stack.Items, stack.Items.Length * 2);
            stack.Items[stack.Count] = new Frame(callee, site);
            return stack.Count++;
        }

        /// <summary>
        /// Records the innermost call ending, passing its result through: <c>CallStack.Exit(f.Call(...))</c> needs no
        /// local variable in the caller, whose stack frame is repeated at every level of recursion.
        /// </summary>
        internal static IValue Exit(IValue result)
        {
            Frames stack = frames!;
            stack.Items[--stack.Count] = default;
            return result;
        }

        /// <summary>Records a call ending, or the stack being unwound to <paramref name="depth"/> by a caught exception.</summary>
        internal static void TrimTo(int depth)
        {
            Frames? stack = frames;
            if (stack is null) return;
            // The slots are cleared so the stack doesn't keep finished calls' functions alive.
            while (stack.Count > depth) stack.Items[--stack.Count] = default;
        }

        /// <summary>The calls in progress, outermost first.</summary>
        internal static Frame[] Capture() => frames is { Count: > 0 } stack ? stack.Items[..stack.Count] : Array.Empty<Frame>();

        /// <summary>
        /// The lines of a stack trace for <paramref name="captured"/>, innermost first: <c>at f (line 3, column 10)</c>,
        /// ending with <c>at &lt;program&gt; (...)</c>, the call made from the top level.
        /// </summary>
        internal static IEnumerable<string> Describe(Frame[] captured)
        {
            if (captured.Length == 0) yield break;

            // An error raised inside a script function, rather than by a call it made, is only known to be in that function.
            if (captured[^1].Callee is FunctionValue innermost) yield return $"at {NameOf(innermost)}";

            for (int i = captured.Length - 1; i >= 0; i--)
            {
                string owner = i == 0 ? "<program>" : NameOf(captured[i - 1].Callee);
                Token? site = captured[i].Site;
                yield return site is { Line: > 0 } ? $"at {owner} (line {site.Line}, column {site.Column})" : $"at {owner}";
            }
        }

        private static string NameOf(IValue function) => function switch
        {
            FunctionValue { Name.Length: > 0 } script => script.Name,
            NativeFunction native => native.Name,
            _ => "<anonymous>",
        };
    }
}
