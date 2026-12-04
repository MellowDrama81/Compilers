using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests;

public class StandardsModuleTests
{
    [Fact]
    public void LinkingChecksReexportsBeforeRunningAnyBody()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(name =>
            name == "dep" ? "globalThis.ran = true; export const found = 1;" : null);
        ModuleRoot entry = Parser.Parse<ModuleRoot>("export { missing } from 'dep';");

        ScriptException error = Assert.Throws<ScriptException>(() => modules.Link("main", entry));
        Assert.Equal("SyntaxError", Assert.IsType<ErrorValue>(error.Value).Name);
        Assert.IsType<UndefinedValue>(runtime.Execute("globalThis.ran;"));
    }

    [Fact]
    public void NamespaceReadsLiveBindingsAcrossAReexportCycle()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(name => name switch
        {
            "a" => "import { bump } from 'b'; export let count = 2; bump();",
            "b" => "import { count } from 'a'; export function bump() { globalThis.read = () => count; } export * from 'a';",
            _ => null,
        });
        modules.Link("a");
        ModuleNamespaceValue exports = modules.GetNamespace("b");
        StringValue count = new("count");
        Assert.Throws<ScriptException>(() => exports[count]);

        using IDisposable jobs = EventLoop.Begin();
        Assert.True(modules.Evaluate("a").IsFulfilled);
        Assert.Same(exports, modules.GetNamespace("b"));
        Assert.Equal(new IntegerValue(2), exports[count]);
        Assert.Equal(new IntegerValue(2), runtime.Execute("read();"));
    }

    [Fact]
    public void EvaluationFailureIsSharedByEveryMemberOfACycle()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(name => name switch
        {
            "a" => "import 'b'; throw new TypeError('from a');",
            "b" => "import 'a'; globalThis.count = (globalThis.count ?? 0) + 1;",
            _ => null,
        });
        modules.Link("a");
        using IDisposable jobs = EventLoop.Begin();
        PromiseValue failure = modules.Evaluate("a");

        Assert.True(failure.IsRejected);
        Assert.Same(failure, modules.Evaluate("b"));
        Assert.Equal(new IntegerValue(1), runtime.Execute("count;"));
    }

    [Fact]
    public void TopLevelAwaitAllowsSiblingModulesToStartBeforeTheImporter()
    {
        EcmaScriptRuntime runtime = new();
        runtime.Execute("globalThis.order = '';");
        EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(name => name switch
        {
            "wait" => "order += 'a'; await Promise.resolve(); order += 'c';",
            "sibling" => "order += 'b';",
            _ => null,
        });
        modules.Link("main", Parser.Parse<ModuleRoot>("import 'wait'; import 'sibling'; order += 'd';"));
        using IDisposable jobs = EventLoop.Begin();
        PromiseValue evaluation = modules.Evaluate("main");
        Assert.True(evaluation.IsPending);

        EventLoop.RunPendingJobs();
        Assert.True(evaluation.IsFulfilled);
        Assert.Equal(new StringValue("abcd"), runtime.Execute("order;"));
    }

    [Fact]
    public void ForAwaitClosesAnAsyncIteratorBeforeTheModuleContinues()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(_ => null);
        modules.Link("main", Parser.Parse<ModuleRoot>("""
            const input = {
                [Symbol.asyncIterator]() { return this; },
                async next() { return { value: 2, done: false }; },
                async return() { await 0; globalThis.closed = true; return {}; }
            };
            for await (const value of input) {
                globalThis.value = value;
                break;
            }
            globalThis.afterClose = globalThis.closed;
            """));
        using IDisposable jobs = EventLoop.Begin();
        PromiseValue evaluation = modules.Evaluate("main");
        EventLoop.RunPendingJobs();

        Assert.True(evaluation.IsFulfilled);
        Assert.Equal(new IntegerValue(2), runtime.Execute("value;"));
        Assert.Equal(BooleanValue.True, runtime.Execute("afterClose;"));
    }
}
