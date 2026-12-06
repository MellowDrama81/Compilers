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
    public void ReturningAnUnstartedIteratorHelperCompletesItBeforeClosing()
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute("""
            let before, after;
            const observed = [];
            before = Iterator.prototype.map.call({
                next() { throw 'unexpected'; },
                return() { observed.push(before.next().done, before.return().done); return {}; }
            }, value => value);
            after = Iterator.prototype.map.call({
                next() { return {value: 1, done: false}; },
                return() {
                    try { after.next(); } catch (error) { observed.push(error instanceof TypeError); }
                    return {};
                }
            }, value => value);
            const result = before.return().done && after.next().value === 1 && after.return().done;
            result && observed.join(',') === 'true,true,true';
            """));
    }

    [Fact]
    public void BorrowedIteratorHelperMethodsRespectTheClosureRealm()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime foreign = new();
        runtime.GlobalObject.DefineOwn(new StringValue("other"), foreign.GlobalObject);
        Assert.Equal(BooleanValue.True, runtime.Execute("""
            const foreignHelper = other.Iterator.prototype.map.call([].values(), x => x);
            const helper = [1].values().map(x => x);
            const yielded = foreignHelper.next.call(helper);
            const completed = foreignHelper.next.call(helper);
            const completedAgain = foreignHelper.next.call(helper);
            const invalid = { next() { return 0; } };
            let stepError, earlyCloseError, lateCloseError;
            try { foreignHelper.next.call(Iterator.prototype.map.call(invalid, x => x)); }
            catch (error) { stepError = error; }
            const closable = Iterator.prototype.map.call({
                next() { return {value: 1, done: false}; },
                return() { return 0; }
            }, x => x);
            const late = Iterator.prototype.map.call({
                next() { return {value: 1, done: false}; },
                return() { return 0; }
            }, x => x);
            late.next();
            try { foreignHelper.return.call(closable); } catch (error) { earlyCloseError = error; }
            try { foreignHelper.return.call(late); } catch (error) { lateCloseError = error; }
            Object.getPrototypeOf(yielded) === Object.prototype && !yielded.done &&
                Object.getPrototypeOf(completed) === other.Object.prototype && completed.done &&
                Object.getPrototypeOf(completedAgain) === other.Object.prototype && completedAgain.done &&
                stepError instanceof TypeError && earlyCloseError instanceof other.TypeError && lateCloseError instanceof TypeError;
            """));
    }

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
    public void AsyncGeneratorQueuesReentrantRequestsWhileSettlingResults()
    {
        EcmaScriptRuntime runtime = new();
        runtime.Execute("""
            const log = [];
            async function* run() { yield 'yield'; log.push('resume'); return 'body'; }
            const gen = run(), marker = {};
            let subsequent, rejected, afterBody, afterReturn;
            let testCompleted = false;
            Object.defineProperty(Object.prototype, 'then', {configurable: true, get() {
                if (!Object.hasOwn(this, 'done')) return;
                if (this.value === 'yield') {
                    log.push('yield-before');
                    subsequent = gen.next();
                    log.push('yield-after');
                } else if (this.value === 'body') {
                    log.push('body-before');
                    rejected = gen.throw(marker).catch(reason => reason === marker);
                    afterBody = gen.return({get then() { log.push('return-start'); }});
                    log.push('body-after');
                } else if (this.done && this.value && Object.hasOwn(this.value, 'then')) {
                    log.push('return-before');
                    afterReturn = gen.next();
                    log.push('return-after');
                } else if (testCompleted) {
                    testCompleted = false;
                    log.push('completed-before');
                    gen.next();
                    log.push('completed-after');
                } else if (this.done) {
                    log.push('done');
                }
            }});
            async function check() {
                await gen.next();
                await subsequent;
                await afterBody;
                const done = (await afterReturn).done;
                testCompleted = true;
                await gen.next();
                globalThis.answer = done && (await rejected) && log.join(',') ===
                    'yield-before,yield-after,resume,body-before,body-after,return-start,' +
                    'return-before,return-after,done,completed-before,done,completed-after';
            }
            check();
            """);
        Assert.Equal(BooleanValue.True, runtime.Execute("answer;"));
    }

    [Fact]
    public void AsyncGeneratorSettlesRequestsInTheirPromiseRealm()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime foreign = new();
        foreign.Execute("globalThis.next = (async function* () {})().next;");
        runtime.GlobalObject.DefineOwn(new StringValue("other"), foreign.GlobalObject);
        runtime.Execute("""
            const revoked = Proxy.revocable(() => {}, {});
            revoked.revoke();
            Object.defineProperty(Object.prototype, 'then', {configurable: true, get() {
                if (this.value === 'yield' && this.done === false) return revoked.proxy;
            }});
            async function* yields() { yield 'yield'; }
            async function* throws() { await 0; throw 'throw'; }
            const yielded = other.next.call(yields());
            const thrown = other.next.call(throws());
            const outcome = error => error instanceof other.TypeError ? 'foreign' :
                error instanceof TypeError ? 'local' : 'unexpected';
            const results = [yielded.catch(outcome), thrown.then(undefined, revoked.proxy).catch(outcome)];
            Promise.all(results).then(values => { globalThis.answer = values.join(','); });
            """);
        Assert.Equal(new StringValue("foreign,foreign"), runtime.Execute("answer;"));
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
    public void PromiseJobsCaptureHandlerRealmsWhenTheyAreQueued()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime foreign = new();
        foreign.Execute("""
            function handler() {}
            function resolveInJobRealm(resolve, reject) {
                resolve(Object.getPrototypeOf(resolve) === Function.prototype &&
                    Object.getPrototypeOf(reject) === Function.prototype);
            }
            """);
        runtime.GlobalObject.DefineOwn(new StringValue("other"), foreign.GlobalObject);
        runtime.Execute("""
            const revocable = () => Proxy.revocable(other.handler, {});
            const errorRealm = error => error instanceof other.TypeError ? 'foreign' :
                error instanceof TypeError ? 'local' : 'unexpected';
            const beforeSettlement = revocable();
            let settle;
            const pending = new Promise(resolve => { settle = resolve; });
            const pendingJob = pending.then(beforeSettlement.proxy).catch(errorRealm);
            beforeSettlement.revoke();
            settle();

            const afterQueueing = revocable();
            const reactionJob = Promise.resolve().then(afterQueueing.proxy).catch(errorRealm);
            afterQueueing.revoke();

            const rejectionHandler = revocable();
            const rejectionJob = Promise.reject(0).then(undefined, rejectionHandler.proxy).catch(errorRealm);
            rejectionHandler.revoke();

            const lateThen = revocable();
            const thenableJob = Promise.resolve({ then: lateThen.proxy }).catch(errorRealm);
            lateThen.revoke();
            const revokedThen = revocable();
            revokedThen.revoke();
            const alreadyRevokedJob = Promise.resolve({ then: revokedThen.proxy }).catch(errorRealm);
            const functions = Promise.resolve({ then: other.resolveInJobRealm });

            let result;
            Promise.all([pendingJob, reactionJob, rejectionJob, thenableJob, alreadyRevokedJob, functions])
                .then(values => { result = values.join(','); });
            """);
        Assert.Equal(new StringValue("local,foreign,foreign,foreign,local,true"), runtime.Execute("result;"));
    }

    [Fact]
    public void BorrowedPromiseMethodsExposeInternalCallbacksInTheirOwnRealm()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime foreign = new();
        foreign.Execute("""
            globalThis.External = class {
                constructor(executor) {
                    globalThis.executorPrototype = Object.getPrototypeOf(executor);
                    executor(() => {}, () => {});
                }
            };
            globalThis.receiver = {
                then(fulfilled, rejected) {
                    globalThis.finallyPrototypes = [Object.getPrototypeOf(fulfilled), Object.getPrototypeOf(rejected)];
                }
            };
            """);
        runtime.GlobalObject.DefineOwn(new StringValue("other"), foreign.GlobalObject);
        Assert.Equal(BooleanValue.True, runtime.Execute("""
            Promise.resolve.call(other.External, 1);
            Promise.prototype.finally.call(other.receiver, () => {});
            other.executorPrototype === Function.prototype &&
                other.finallyPrototypes[0] === Function.prototype &&
                other.finallyPrototypes[1] === Function.prototype;
            """));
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
