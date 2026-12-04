using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests;

public class StandardsBinaryDataTests
{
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
}
