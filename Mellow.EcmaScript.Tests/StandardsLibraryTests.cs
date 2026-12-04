using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests;

public class StandardsLibraryTests
{
    [Fact]
    public void JsonReviverReceivesOriginalLoneSurrogateSource()
    {
        IValue result = new EcmaScriptRuntime().Execute("""
            const original = '"' + String.fromCharCode(0xd800) + '"';
            let source;
            const value = JSON.parse(original, (_, parsed, context) => {
                source = context.source;
                return parsed;
            });
            value.charCodeAt(0) === 0xd800 && source === original &&
                JSON.stringify(value) === '"\\ud800"';
            """);
        Assert.Equal(BooleanValue.True, result);
    }

    [Fact]
    public void WeakReferenceKeepsTargetUntilJobBoundary()
    {
        EcmaScriptRuntime runtime = new();
        NativeFunction forceCollection = new("forceCollection", (_, _) =>
        {
            GC.Collect();
            return UndefinedValue.Instance;
        });
        runtime.GlobalObject.DefineOwn(new StringValue("forceCollection"), forceCollection);
        IValue kept = runtime.Execute("""
            var reference = new WeakRef({});
            var held;
            var registry = new FinalizationRegistry(value => held = value);
            registry.register(reference.deref(), 42);
            forceCollection();
            reference.deref() !== undefined;
            """);
        Assert.Equal(BooleanValue.True, kept);

        GC.Collect();
        runtime.Execute("void 0;");
        IValue collected = runtime.Execute("reference.deref() === undefined && held === 42;");
        Assert.Equal(BooleanValue.True, collected);
    }

    [Fact]
    public void DateTimeFormatUsesPrimaryIdentifiersAndIanaTransitions()
    {
        IValue result = new EcmaScriptRuntime().Execute("""
            const aliases = new Intl.DateTimeFormat('en', { timeZone: 'etc/gmt' }).resolvedOptions().timeZone === 'UTC' &&
                new Intl.DateTimeFormat('en', { timeZone: 'Asia/Calcutta' }).resolvedOptions().timeZone === 'Asia/Kolkata' &&
                new Intl.DateTimeFormat('en', { timeZone: 'Pacific/Truk' }).resolvedOptions().timeZone === 'Pacific/Chuuk';
            const troll = new Intl.DateTimeFormat('en', { timeZone: 'Antarctica/Troll', hour: 'numeric', hourCycle: 'h23' });
            function hour(month) {
                return +troll.formatToParts(Date.UTC(2040, month, 1)).find(part => part.type === 'hour').value;
            }
            aliases && hour(0) === 0 && hour(6) === 2;
            """);
        Assert.Equal(BooleanValue.True, result);
    }
}
