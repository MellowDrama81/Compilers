using System.Runtime.CompilerServices;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// Stops runaway recursion before it overflows the .NET stack. A stack overflow can't be caught and would end the
    /// host process; instead, scripts get a catchable <c>RangeError: Maximum call stack size exceeded</c>, as in JavaScript.
    /// </summary>
    /// <remarks>
    /// The check asks .NET whether there's still a safe amount of stack left, rather than counting calls, so it adapts
    /// to the thread's stack size and to how much stack each call uses.
    /// </remarks>
    public static class StackGuard
    {
        public static void Check()
        {
            if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
                throw new ScriptException(new ErrorValue("RangeError", "Maximum call stack size exceeded"));
        }
    }
}
