using Mellow.EcmaScript.Builtins;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests;

public class StandardsBinaryDataTests
{
    [Fact]
    public void BufferViewsCheckWideIndicesAfterTheRequiredConversions()
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute("""
            const buffer = new ArrayBuffer(8);
            const view = new DataView(buffer);
            const wide = 2 ** 31;
            const marker = {};
            let conversions = 0;
            const value = { valueOf() { conversions++; throw marker; } };
            function raised(call) {
                try { call(); } catch (error) { return error; }
            }
            const setterConverted = raised(() => view.setUint8(wide, value)) === marker;
            const unsafeOffset = raised(() => view.setUint8(2 ** 53, value)) instanceof RangeError;
            const attachedBounds = raised(() => view.getUint8(wide)) instanceof RangeError;
            buffer.transfer();
            const getterDetached = raised(() => view.getUint8(wide)) instanceof TypeError;
            const viewDetached = raised(() => new DataView(buffer, wide)) instanceof TypeError;
            const typedLengthConverted = raised(() => new Uint16Array(buffer, wide, value)) === marker;
            const typedMisaligned = raised(() => new Uint16Array(buffer, wide + 1, value)) instanceof RangeError;
            const typedOffsetDetached = raised(() => new Uint16Array(buffer, wide)) instanceof TypeError;
            const typedLengthDetached = raised(() => new Uint16Array(buffer, 0, wide)) instanceof TypeError;
            setterConverted && unsafeOffset && attachedBounds && getterDetached && viewDetached &&
                typedLengthConverted && typedMisaligned && typedOffsetDetached && typedLengthDetached &&
                conversions === 2;
            """));
    }

    [Fact]
    public void ViewsTrackResizingAndTransfers()
    {
        IValue result = new EcmaScriptRuntime().Execute("""
            const buffer = new ArrayBuffer(6, { maxByteLength: 10 });
            const fixed = new Uint16Array(buffer, 2, 2);
            const tracking = new Uint16Array(buffer, 2);
            const view = new DataView(buffer, 2);
            tracking[0] = 10;
            buffer.resize(4);
            const shrunken = fixed.length === 0 && fixed.byteOffset === 0 && tracking.length === 1;
            buffer.resize(9);
            const restored = fixed.length === 2 && tracking.length === 3 && tracking[0] === 10 &&
                tracking[1] === 0 && view.byteLength === 7;
            const transfer = buffer.transfer(8);
            const transferred = buffer.detached && tracking.length === 0 && transfer.resizable &&
                transfer.maxByteLength === 10 && new Uint16Array(transfer, 2)[0] === 10;
            shrunken && restored && transferred;
            """);
        Assert.Equal(BooleanValue.True, result);
    }

    [Fact]
    public void IteratorCanResumeAfterAnOutOfBoundsViewRecovers()
    {
        IValue result = new EcmaScriptRuntime().Execute("""
            const buffer = new ArrayBuffer(4, { maxByteLength: 8 });
            const array = new Uint8Array(buffer, 2, 2);
            array[0] = 31;
            const values = array.values();
            buffer.resize(1);
            let rejected;
            try { values.next(); } catch (error) { rejected = error instanceof TypeError; }
            buffer.resize(4);
            array[0] = 42;
            rejected && values.next().value === 42 && values.next().value === 0 && values.next().done;
            """);
        Assert.Equal(BooleanValue.True, result);
    }

    [Fact]
    public void AtomicsNotifyResolvesTheOldestWaiterOnTheOwningLoop()
    {
        EcmaScriptRuntime runtime = new();
        using IDisposable loop = EventLoop.Begin();
        runtime.Execute("""
            const buffer = new SharedArrayBuffer(4, { maxByteLength: 8 });
            const words = new Int32Array(buffer);
            const first = Atomics.waitAsync(words, 0, 0);
            const second = Atomics.waitAsync(words, 0, 0);
            let history = '';
            first.value.then(status => { history += 'first:' + status; });
            second.value.then(status => { history += ',second:' + status; });
            buffer.grow(8);
            const notifiedFirst = Atomics.notify(new Int32Array(buffer), 0, 1);
            """);
        EventLoop.RunPendingJobs();
        Assert.Equal(BooleanValue.True, runtime.Execute("notifiedFirst === 1 && history === 'first:ok' && words.length === 2;"));
        runtime.Execute("Atomics.notify(words, 0);");
        EventLoop.RunPendingJobs();
        Assert.Equal(new StringValue("first:ok,second:ok"), runtime.Execute("history;"));
    }

    [Fact]
    public async Task AtomicsOnOverlappingViewsPreserveUpdatesAcrossAgentsAndGrowth()
    {
        EcmaScriptRuntime owner = new();
        ArrayBufferValue buffer = Assert.IsType<ArrayBufferValue>(
            owner.Execute("const shared = new SharedArrayBuffer(8, { maxByteLength: 8192 }); shared;"));
        const int iterations = 2_000;
        int lowWord = BitConverter.IsLittleEndian ? 0 : 1;
        using Barrier ready = new(3);
        NativeFunction arrive = new("arrive", (_, _) =>
        {
            Assert.True(ready.SignalAndWait(TimeSpan.FromSeconds(20)));
            return UndefinedValue.Instance;
        });
        EcmaScriptRuntime wide = Agent();
        EcmaScriptRuntime narrow = Agent();
        owner.GlobalObject.DefineOwn(new StringValue("arrive"), arrive);

        await Task.WhenAll(
            RunAgent(wide, $$"""
                const view = new BigUint64Array(receiveBuffer());
                arrive();
                for (let n = 0; n < {{iterations}}; n++) Atomics.add(view, 0, 1n << 32n);
                """),
            RunAgent(narrow, $$"""
                const view = new Uint32Array(receiveBuffer());
                arrive();
                for (let n = 0; n < {{iterations}}; n++) Atomics.add(view, {{lowWord}}, 1);
                """),
            RunAgent(owner, "arrive(); shared.grow(4096); shared.grow(8192);"));

        Assert.Equal(BooleanValue.True, owner.Execute($$"""
            const observed = new BigUint64Array(shared);
            Atomics.load(observed, 0) === ({{iterations}}n << 32n) + {{iterations}}n &&
                observed.length === 1024 && Atomics.load(observed, 1023) === 0n;
            """));

        EcmaScriptRuntime Agent()
        {
            EcmaScriptRuntime agent = new();
            agent.GlobalObject.DefineOwn(new StringValue("arrive"), arrive);
            agent.GlobalObject.DefineOwn(new StringValue("receiveBuffer"), new NativeFunction("receiveBuffer", (_, _) => buffer.Share()));
            return agent;
        }

        static Task RunAgent(EcmaScriptRuntime agent, string source) => Task.Factory.StartNew(
            () => agent.Execute(source), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }
}
