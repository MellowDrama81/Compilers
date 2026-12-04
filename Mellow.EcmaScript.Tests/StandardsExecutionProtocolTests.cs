using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests;

public class StandardsExecutionProtocolTests
{
    [Theory]
    [InlineData("""
        let result = { done: false, get value() { throw 0; } };
        const source = { [Symbol.iterator]() { return this; }, next(v) { return result; } };
        function* run() { yield* source; }
        run().next() === result;
        """)]
    [InlineData("""
        let closed = 0;
        const source = { next() { return { value: 1 }; }, return() { closed++; throw 2; } };
        let error;
        try { Iterator.prototype.map.call(source, () => { throw 3; }).next(); } catch (thrown) { error = thrown; }
        closed === 1 && error === 3;
        """)]
    [InlineData("""
        let closed = 0;
        const source = { next() { throw 1; }, return() { closed++; return {}; } };
        let helper = Iterator.prototype.take.call(source, 0);
        helper.next().done && closed === 1;
        """)]
    public void ObservesIteratorProtocol(string source) =>
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute(source));

    [Fact]
    public void DelegatedAsyncReturnPassesTheAwaitedValueToTheReturnMethod()
    {
        EcmaScriptRuntime runtime = new();
        runtime.Execute("""
            const source = {
                [Symbol.asyncIterator]() { return this; },
                next() { return { value: 1, done: false }; },
                return(value) { return { value: value + 1, done: true }; }
            };
            async function* run() { yield* source; }
            const generator = run();
            generator.next().then(() => generator.return(Promise.resolve(4))).then(result => {
                globalThis.answer = result.done ? result.value : 0;
            });
            """);
        Assert.Equal(new IntegerValue(5), runtime.Execute("answer;"));
    }

    [Fact]
    public void PromiseCombinatorsUseTheReceiverAndCloseAfterAnAbruptResolve()
    {
        EcmaScriptRuntime runtime = new();
        runtime.Execute("""
            let history = '';
            class Derived extends Promise {
                static resolve(value) {
                    history += 'r';
                    throw value;
                }
            }
            const items = {
                [Symbol.iterator]() { return this; },
                next() { history += 'n'; return { value: 17 }; },
                return() { history += 'c'; return {}; }
            };
            const result = Derived.all(items);
            result.catch(reason => { globalThis.answer = result instanceof Derived && reason === 17 && history === 'nrc'; });
            """);
        Assert.Equal(BooleanValue.True, runtime.Execute("answer;"));
    }

    [Fact]
    public void JsonImportsShareTheSameNamespaceAndPreserveDataProperties()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(
            name => name == "data" ? """{"__proto__":17}""" : null,
            supportsImportAttribute: (key, value) => key == "type" && value == "json");
        modules.Link("main", Parser.Parse<ModuleRoot>("""
            import * as data from 'data' with { type: 'json' };
            const imported = await import('data', { with: { type: 'json' } });
            globalThis.answer = data === imported && Object.hasOwn(imported.default, '__proto__') &&
                imported.default.__proto__ === 17 && Object.getPrototypeOf(imported) === null;
            """));
        using IDisposable jobs = EventLoop.Begin();
        PromiseValue evaluation = modules.Evaluate("main");
        EventLoop.RunPendingJobs();

        Assert.True(evaluation.IsFulfilled);
        Assert.Equal(BooleanValue.True, runtime.Execute("answer;"));
    }

    [Fact]
    public void ScriptDynamicImportsUseTheModuleGraphAndParsedSourceName()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(
            name => name == "entry.js:dependency" ? "export const answer = 17;" : null,
            (specifier, referrer) => referrer + ":" + specifier);
        ScriptRoot script = Parser.Parse<ScriptRoot>("import('dependency').then(ns => globalThis.answer = ns.answer);",
            new ParseOptions("entry.js"));

        modules.ExecuteScript(script);

        Assert.Equal(new IntegerValue(17), runtime.Execute("answer;"));
    }
}
