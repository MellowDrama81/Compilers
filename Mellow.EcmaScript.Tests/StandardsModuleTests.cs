using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests;

public class StandardsModuleTests
{
    [Fact]
    public void StaticAndDynamicImportsShareSuccessfulRequestsByReferrerAndAttributes()
    {
        EcmaScriptRuntime runtime = new();
        int resolutions = 0;
        EcmaScriptRuntime.ModuleGraph graph = runtime.CreateModuleGraph(name => name switch
        {
            "entry" => """
                import * as initial from 'dep' with { flavor: 'a', mode: 'strict' };
                const same = await import('dep', {with: {mode: 'strict', flavor: 'a'}});
                const changed = await import('dep', {with: {flavor: 'b', mode: 'strict'}});
                const repeat = await import('dep', {with: {mode: 'strict', flavor: 'b'}});
                export const ok = initial === same && changed === repeat && changed.value === 2;
                """,
            "version1" => "export const value = 1;",
            "version2" => "export const value = 2;",
            "version3" => "export const value = 3;",
            _ => null,
        }, (_, _) => $"version{++resolutions}", (key, _) => key is "flavor" or "mode");

        Assert.True(graph.ExecuteModule("entry").IsFulfilled);
        Assert.Equal(BooleanValue.True, graph.GetNamespace("entry")[new StringValue("ok")]);
        graph.ExecuteScript("""
            import('dep', {with: {flavor: 'a', mode: 'strict'}})
                .then(module => { globalThis.answer = module.value; });
            """, "entry");
        Assert.Equal(new IntegerValue(3), runtime.Execute("answer;"));
        Assert.Equal(3, resolutions);
    }

    [Fact]
    public void AFailedModuleLoadDoesNotReserveTheRequest()
    {
        EcmaScriptRuntime runtime = new();
        int resolutions = 0;
        EcmaScriptRuntime.ModuleGraph graph = runtime.CreateModuleGraph(
            name => name == "available" ? "export const value = 17;" : null,
            (_, _) => ++resolutions == 1 ? "missing" : "available");

        graph.ExecuteScript("""
            import('dep').catch(() => import('dep'))
                .then(module => { globalThis.answer = module.value; });
            """, "entry");
        Assert.Equal(new IntegerValue(17), runtime.Execute("answer;"));
        Assert.Equal(2, resolutions);
    }

    [Fact]
    public void DynamicImportSettlesInItsPromiseRealmAcrossModuleHosts()
    {
        using IDisposable allow = Interpreter.AllowEval();
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime foreign = new();
        runtime.GlobalObject.DefineOwn(new StringValue("other"), foreign.GlobalObject);
        EcmaScriptRuntime.ModuleGraph graph = runtime.CreateModuleGraph(name => name == "dep" ? """
            const revoked = Proxy.revocable(() => {}, {});
            revoked.revoke();
            export const then = revoked.proxy;
            """ : null);

        graph.ExecuteScript("""
            const load = other.Function("return import('dep');");
            const request = load();
            request.catch(error => {
                globalThis.answer = request instanceof other.Promise && error instanceof other.TypeError;
            });
            """, "script");
        Assert.Equal(BooleanValue.True, runtime.Execute("answer;"));
    }

    [Fact]
    public void DynamicCodeUsesTheActiveScriptOrModuleForImportResolution()
    {
        using IDisposable allow = Interpreter.AllowEval();
        EcmaScriptRuntime runtime = new();
        List<string> referrers = [];
        EcmaScriptRuntime.ModuleGraph graph = runtime.CreateModuleGraph(name => name switch
        {
            "entry" => """
                await 0;
                export const indirect = () => { const promise = (0, eval)("import('dep')"); return promise; };
                export const dynamic = Function("return import('dep')");
                export const resumed = async () => { await 0; return (0, eval)("import('dep')"); };
                export const generator = function* () { yield 0; yield (0, eval)("import('dep')"); };
                export const asyncGenerator = async function* () { await 0; yield (0, eval)("import('dep')"); };
                export class WithImport { request = import('dep'); }
                """,
            "entry/dep" => "export const value = 17;",
            "script/dep" => "export const value = 29;",
            "later/dep" => "export const value = 37;",
            _ => null,
        }, (specifier, referrer) => { referrers.Add(referrer); return $"{referrer}/{specifier}"; });
        Assert.True(graph.ExecuteModule("entry").IsFulfilled);
        runtime.GlobalObject.DefineOwn(new StringValue("entry"), graph.GetNamespace("entry"));

        graph.ExecuteScript("""
            const onFailure = error => error.name;
            const iterator = entry.generator();
            iterator.next();
            const values = [entry.indirect(), entry.dynamic(), entry.resumed(), iterator.next().value,
                entry.asyncGenerator().next().then(result => result.value), (0, eval)("import('dep')"),
                Promise.resolve("import('dep')").then(eval), new entry.WithImport().request];
            Promise.all(values.map(p => p.then(namespace => namespace.value, onFailure)))
                .then(results => { globalThis.answer = results.join(','); });
            let settle;
            new Promise(resolve => { settle = resolve; }).then(eval)
                .then(namespace => { globalThis.laterAnswer = namespace.value; });
            """, "script");
        graph.ExecuteScript("""settle("import('dep')");""", "later");
        Assert.Equal(new StringValue("17,17,17,17,17,29,29,17"), runtime.Execute("answer;"));
        Assert.Equal(new IntegerValue(37), runtime.Execute("laterAnswer;"));
        Assert.Single(referrers, referrer => referrer == "entry");
        Assert.Single(referrers, referrer => referrer == "script");
        Assert.Single(referrers, referrer => referrer == "later");
    }

    [Fact]
    public void DynamicImportReadsAllEnumerableAttributesBeforeValidatingTheirValues()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(_ => null);
        PromiseValue result = Assert.IsType<PromiseValue>(modules.ExecuteScript("""
            const marker = {};
            let trace = '';
            const attributes = new Proxy({ first: 0, second: 'json' }, {
                getOwnPropertyDescriptor(target, key) {
                    trace += 'descriptor ' + key + ';';
                    return Reflect.getOwnPropertyDescriptor(target, key);
                },
                get(target, key) {
                    trace += 'get ' + key + ';';
                    if (key === 'second') throw marker;
                    return Reflect.get(target, key);
                },
            });
            const promise = import('unused', { with: attributes });
            promise.catch(() => {});
            promise;
            """));

        Assert.True(result.IsRejected);
        Assert.Same(runtime.Execute("marker;"), result.Result);
        Assert.Equal(new StringValue("descriptor first;get first;descriptor second;get second;"), runtime.Execute("trace;"));
    }

    [Fact]
    public void DynamicImportValidatesValuesBeforeConsultingTheHost()
    {
        EcmaScriptRuntime runtime = new();
        List<string> consulted = [];
        EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(_ => null, supportsImportAttribute: (key, _) =>
        {
            consulted.Add(key);
            return true;
        });
        PromiseValue result = Assert.IsType<PromiseValue>(
            modules.ExecuteScript("""
                const promise = import('unused', { with: { first: 'ok', second: 0 } });
                promise.catch(() => {});
                promise;
                """));

        Assert.True(result.IsRejected);
        Assert.Equal("TypeError", Assert.IsType<ErrorValue>(result.Result).Name);
        Assert.Empty(consulted);
    }

    [Fact]
    public void ExecuteModuleSharesTheScriptRealmAndCachesEvaluation()
    {
        EcmaScriptRuntime runtime = new();
        runtime.GlobalObject.DefineOwn(new StringValue("offset"), new IntegerValue(2));
        runtime.Execute("let base = 40;");
        EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(name => name switch
        {
            "app/main.js" => "import { value } from './dep.js'; export const answer = await Promise.resolve(value + offset);",
            "app/dep.js" => "globalThis.loads = (globalThis.loads ?? 0) + 1; export const value = base;",
            _ => null,
        }, (specifier, referrer) => referrer[..(referrer.LastIndexOf('/') + 1)] + specifier[2..]);

        PromiseValue evaluation = modules.ExecuteModule("app/main.js");

        Assert.True(evaluation.IsFulfilled);
        Assert.Equal(new IntegerValue(42), modules.GetNamespace("app/main.js")[new StringValue("answer")]);
        Assert.Same(evaluation, modules.ExecuteModule("app/main.js"));
        modules.ExecuteScript("import('./main.js').then(module => globalThis.answer = module.answer);", "app/script.js");
        Assert.Equal(new IntegerValue(42), runtime.Execute("answer;"));
        Assert.Equal(new IntegerValue(1), runtime.Execute("loads;"));
        Assert.IsType<UndefinedValue>(new EcmaScriptRuntime().Execute("globalThis.answer;"));
    }

    [Fact]
    public void ExecuteModuleReturnsEvaluationRejectionToTheHost()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(_ => null);
        ModuleRoot root = Parser.Parse<ModuleRoot>("await Promise.reject(new TypeError('failed'));");

        PromiseValue evaluation = modules.ExecuteModule("main", root);

        Assert.True(evaluation.IsRejected);
        Assert.Equal("TypeError", Assert.IsType<ErrorValue>(evaluation.Result).Name);
        runtime.RunPendingJobs();
    }

    [Fact]
    public void AModuleWaitingForTheHostResumesOnTheRuntimeQueue()
    {
        EcmaScriptRuntime runtime = new();
        var modules = runtime.CreateModuleGraph(_ => null);
        ModuleRoot root = Parser.Parse<ModuleRoot>("""
            export const answer = await new Promise(resolve => globalThis.supplyAnswer = resolve);
            """);

        PromiseValue evaluation = modules.ExecuteModule("main", root);
        Assert.True(evaluation.IsPending);

        runtime.Execute("supplyAnswer(42);");

        Assert.True(evaluation.IsFulfilled);
        Assert.Equal(new IntegerValue(42), modules.GetNamespace("main")[new StringValue("answer")]);
    }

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
