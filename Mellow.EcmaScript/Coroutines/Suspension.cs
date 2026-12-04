using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Coroutines
{
    /// <summary>Why a generator or async function paused.</summary>
    internal enum SuspensionKind
    {
        /// <summary><c>yield value</c>: hand a value to whoever called <c>next()</c>.</summary>
        Yield,
        /// <summary>The result of forwarding a delegated yield.</summary>
        DelegatedYield,
        /// <summary><c>await value</c>: wait for a promise to settle.</summary>
        Await,
    }

    /// <summary>How a paused generator or async function is continued.</summary>
    internal enum ResumeKind
    {
        /// <summary>With a value, which the <c>yield</c> or <c>await</c> expression gives.</summary>
        Next,
        /// <summary>By throwing a value at the <c>yield</c> or <c>await</c>, as <c>generator.throw(e)</c> and a rejected promise do.</summary>
        Throw,
        /// <summary>By returning from the <c>yield</c>, as <c>generator.return(v)</c> does: <c>finally</c> blocks still run.</summary>
        Return,
    }

    /// <summary>
    /// A pause at a <c>yield</c> or <c>await</c>. The resumable interpreter (<see cref="Resumable"/>) hands one up to
    /// whatever is driving the function, which later calls <see cref="Resume"/> and continues the interpreter; the
    /// paused expression then reads <see cref="Result"/>.
    /// </summary>
    internal sealed class Suspension
    {
        public Suspension(SuspensionKind kind, IValue value)
        {
            Kind = kind;
            Value = value;
        }

        public SuspensionKind Kind { get; }

        /// <summary>The value yielded, or the value awaited.</summary>
        public IValue Value { get; }

        public ResumeKind ResumeKind { get; private set; }
        public IValue ResumeValue { get; private set; } = UndefinedValue.Instance;

        public void Resume(ResumeKind kind, IValue value)
        {
            ResumeKind = kind;
            ResumeValue = value;
        }

        /// <summary>What the <c>yield</c> or <c>await</c> expression gives, or the exception it throws.</summary>
        public IValue Result() => ResumeKind switch
        {
            ResumeKind.Throw => throw new ScriptException(ResumeValue),
            ResumeKind.Return => throw new GeneratorReturn(ResumeValue),
            _ => ResumeValue,
        };
    }

    /// <summary>
    /// Unwinds a generator for <c>generator.return(value)</c>, running its <c>finally</c> blocks on the way. Script
    /// <c>catch</c> blocks don't see it.
    /// </summary>
    internal sealed class GeneratorReturn : Exception
    {
        public GeneratorReturn(IValue value) : base("Generator returned")
        {
            Value = value;
        }

        public IValue Value { get; }
    }

    /// <summary>Where a resumable evaluation leaves its value, since an iterator method can't return one.</summary>
    internal sealed class Slot<T>
    {
        public Slot(T value)
        {
            Value = value;
        }

        public T Value { get; set; }
    }
}
