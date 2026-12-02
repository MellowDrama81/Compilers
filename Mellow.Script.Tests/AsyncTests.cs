using System.Diagnostics;
using Mellow.Script.Values;
using static Mellow.Script.Tests.ScriptRunner;

namespace Mellow.Script.Tests
{
    /// <summary>
    /// Promises, <c>async</c>/<c>await</c> (including at the top level of a program), the order jobs run in, unhandled
    /// rejections, and timers.
    /// </summary>
    public class AsyncTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // Promises
            ("{ return new Promise(resolve => resolve(1)); }", "Promise {1}"),
            ("{ return new Promise(() => {}); }", "Promise {<pending>}"),
            ("{ var p = Promise.reject(Error(\"no\")); p.catch(e => e); return p; }", "Promise {<rejected> Error: no}"),
            ("{ return Promise.resolve(\"a\"); }", "Promise {\"a\"}"),
            ("{ var p = Promise.resolve(1); return Promise.resolve(p) === p; }", "true"),
            ("{ var log = []; Promise.resolve(2).then(v => log.push(v)); log.push(1); return log; }", "[1, 2]"),
            ("{ var out; Promise.resolve(2).then(v => v * 10).then(v => { out = v; }); return [out]; }", "[undefined]"),
            ("{ var p = Promise.resolve(2).then(v => v * 10).then(v => v + 1); return p; }", "Promise {21}"),
            ("{ return Promise.resolve(1).then(v => { throw Error(\"in then\"); }).catch(e => e.message); }", "Promise {\"in then\"}"),
            ("{ return Promise.reject(1).then(v => \"skipped\").catch(e => \"caught \" + e); }", "Promise {\"caught 1\"}"),
            ("{ return Promise.reject(1).then(null, e => \"second argument \" + e); }", "Promise {\"second argument 1\"}"),
            ("{ return Promise.resolve(1).then(5); }", "Promise {1}"),
            ("{ var log = []; return Promise.resolve(1).finally(() => log.push(\"f\")).then(v => [v, log]); }", "Promise {[1, [\"f\"]]}"),
            ("{ return Promise.reject(\"r\").finally(() => \"ignored\").catch(e => e); }", "Promise {\"r\"}"),
            ("{ return Promise.resolve(1).finally(() => { throw \"from finally\"; }).catch(e => e); }", "Promise {\"from finally\"}"),
            ("{ return new Promise((resolve, reject) => { resolve(1); reject(2); resolve(3); }); }", "Promise {1}"),
            ("{ return new Promise(() => { throw Error(\"executor\"); }).catch(e => e.message); }", "Promise {\"executor\"}"),
            ("{ return new Promise(resolve => resolve(Promise.resolve(\"inner\"))); }", "Promise {\"inner\"}"),
            ("{ var thenable = {then(resolve) { resolve(\"from thenable\"); }}; return Promise.resolve(thenable); }", "Promise {\"from thenable\"}"),
            ("{ var resolveLater; var p = new Promise(resolve => { resolveLater = resolve; }); resolveLater(p); return p.catch(e => e.message); }", "Promise {\"Chaining cycle detected for promise\"}"),
            ("{ return [typeof Promise.resolve(1), Promise.resolve(1) instanceof Promise, {} instanceof Promise]; }", "[\"object\", true, false]"),
            ("{ Promise(() => {}); }", "ERROR Promise constructor cannot be invoked without 'new'"),
            ("{ new Promise(1); }", "ERROR Promise resolver 1 is not a function"),

            // Combinators
            ("{ return Promise.all([1, Promise.resolve(2), new Promise(r => r(3))]); }", "Promise {[1, 2, 3]}"),
            ("{ return Promise.all([]); }", "Promise {[]}"),
            ("{ return Promise.all([1, Promise.reject(\"bad\"), 3]).catch(e => e); }", "Promise {\"bad\"}"),
            ("{ return Promise.allSettled([1, Promise.reject(\"no\")]); }", "Promise {[{status: \"fulfilled\", value: 1}, {status: \"rejected\", reason: \"no\"}]}"),
            ("{ return Promise.race([new Promise(() => {}), Promise.resolve(\"fast\")]); }", "Promise {\"fast\"}"),
            ("{ return Promise.any([Promise.reject(1), Promise.resolve(2)]); }", "Promise {2}"),
            ("{ return Promise.any([Promise.reject(1), Promise.reject(2)]).catch(e => [e.name, e.errors]); }", "Promise {[\"AggregateError\", [1, 2]]}"),
            ("{ function* g() { yield 1; yield 2; } return Promise.all(g()); }", "Promise {[1, 2]}"),
            ("{ Promise.all(5); }", "ERROR 5 is not iterable, so it can't be passed to Promise.all"),

            // async functions
            ("{ async function f() { return 1; } return f(); }", "Promise {1}"),
            ("{ async function f() {} return f(); }", "Promise {null}"),
            ("{ async function f() { throw Error(\"async throw\"); } return f().catch(e => e.message); }", "Promise {\"async throw\"}"),
            ("{ async function f() { var x = await 2; var y = await Promise.resolve(3); return x * y; } return f(); }", "Promise {6}"),
            ("{ async function f() { try { await Promise.reject(Error(\"awaited\")); } catch (e) { return \"caught \" + e.message; } } return f(); }", "Promise {\"caught awaited\"}"),
            ("{ async function f() { try { return await Promise.reject(1); } finally { return \"finally wins\"; } } return f(); }", "Promise {\"finally wins\"}"),
            ("{ var log = []; async function f() { log.push(\"start\"); await null; log.push(\"after await\"); } f(); log.push(\"sync\"); return log; }", "[\"start\", \"sync\", \"after await\"]"),
            ("{ var f = async x => x + 1; var g = async (a, b) => { return a * b; }; var h = async () => \"h\"; return Promise.all([f(1), g(2, 3), h()]); }", "Promise {[2, 6, \"h\"]}"),
            ("{ var o = {n: 5, async get() { return this.n; }}; return o.get(); }", "Promise {5}"),
            ("{ var double = async x => (await x) * 2; return double(Promise.resolve(4)); }", "Promise {8}"),
            ("{ var ids = [1, 2]; var load = async id => ({id, name: await Promise.resolve(\"n\" + id)}); return Promise.all(ids.map(load)); }", "Promise {[{id: 1, name: \"n1\"}, {id: 2, name: \"n2\"}]}"),
            ("{ class Api { static async fetch(x) { return {data: x}; } async load() { const r = await Api.fetch(7); return r.data; } } return new Api().load(); }", "Promise {7}"),
            ("{ var o = {n: 1, f() { return (async () => this.n)(); }}; return o.f(); }", "Promise {1}"),
            ("{ async function f() {} return [typeof f, f]; }", "[\"function\", async function f() { ... }]"),
            ("{ return async x => x; }", "async (x) => { ... }"),
            ("{ async function f() {} new f(); }", "ERROR f is not a constructor"),
            ("{ async function f({a}) { return a; } return f(null).catch(e => e.name); }", "Promise {\"TypeError\"}"),
            ("{ async function f() { yield 1; } return f().catch(e => e.message); }", "Promise {\"yield isn't supported in async functions\"}"),
            ("{ function f() { await 1; } f(); }", "ERROR await is only valid in async functions and at the top level of a program"),
            ("{ var async = 1; async = async + 1; return async; }", "2"),
            ("{ function async(x) { return x; } return async(3); }", "3"),

            // await in loops and expressions
            ("{ async function sum(xs) { var total = 0; for (const x of xs) total += await x; return total; } return sum([1, Promise.resolve(2), 3]); }", "Promise {6}"),
            ("{ async function f() { var r = []; var i = 0; while (await (i < 3)) r.push(i++); return r; } return f(); }", "Promise {[0, 1, 2]}"),
            ("{ async function f() { return [await 1, await 2] .map(x => x * 2); } return f(); }", "Promise {[2, 4]}"),
            ("{ async function f() { return `${await \"a\"}-${await \"b\"}`; } return f(); }", "Promise {\"a-b\"}"),
            ("{ async function f() { return (await {x: {y: 3}}).x.y; } return f(); }", "Promise {3}"),
            ("{ async function f() { return await 1 + await 2; } return f(); }", "Promise {3}"),

            // Concurrent async functions interleave at each await, and a value read before an await isn't read again.
            ("{ var total = 0; async function add(n) { total += await n; } return Promise.all([add(1), add(2)]).then(() => total); }", "Promise {2}"),
            ("{ var log = []; async function worker(name) { for (var i = 0; i < 2; i++) { log.push(name + i); await null; } } return Promise.all([worker(\"a\"), worker(\"b\")]).then(() => log); }",
             "Promise {[\"a0\", \"b0\", \"a1\", \"b1\"]}"),

            // Job order matches JavaScript's.
            ("{ var log = []; Promise.resolve().then(() => log.push(1)); (async () => { log.push(0); await null; log.push(2); })(); queueMicrotask(() => log.push(3)); log.push(\"sync\"); return Promise.resolve().then(() => log); }",
             "Promise {[0, \"sync\", 1, 2, 3]}"),
            ("{ var log = []; Promise.resolve().then(() => { log.push(\"a1\"); Promise.resolve().then(() => log.push(\"a2\")); }); Promise.resolve().then(() => log.push(\"b1\")); return new Promise(r => queueMicrotask(() => queueMicrotask(() => r(log)))); }",
             "Promise {[\"a1\", \"b1\", \"a2\"]}"),

            // Top-level await
            ("{ var x = await Promise.resolve(5); return x * 2; }", "10"),
            ("{ async function f() { return \"done\"; } return await f(); }", "done"),
            ("{ var log = []; for (const p of [Promise.resolve(1), 2]) log.push(await p); return log; }", "[1, 2]"),
            ("{ try { await Promise.reject(Error(\"top\")); } catch (e) { return e.message; } }", "top"),
            ("{ await Promise.reject(Error(\"uncaught at top\")); }", "ERROR uncaught at top"),
            ("{ await new Promise(() => {}); }", "ERROR The program is awaiting a promise that never settles"),
            ("{ var r = await Promise.all([1, 2].map(async x => x * 3)); return r; }", "[3, 6]"),

            // Unhandled rejections fail the program, as in Node, unless something handles them before the jobs run out.
            ("{ Promise.reject(Error(\"nobody handled this\")); return 1; }", "ERROR nobody handled this"),
            ("{ async function f() { throw Error(\"lost\"); } f(); return 1; }", "ERROR lost"),
            ("{ var p = Promise.reject(1); p.catch(() => {}); return 2; }", "2"),
            ("{ var p = Promise.reject(1); Promise.resolve().then(() => p.catch(() => {})); return 3; }", "3"),

            // The README's example
            ("{ const sleep = ms => new Promise(resolve => setTimeout(resolve, ms)); async function fetchUser(id) { return id == 2 ? null : {name: \"user\" + id}; } " +
             "async function load(id) { const user = await fetchUser(id); if (!user) throw Error(\"no user \" + id); return user.name; } " +
             "try { const names = await Promise.all([1, 2].map(load)); return names; } catch (e) { return e.message; } }", "no user 2"),
            ("{ const sleep = ms => new Promise(resolve => setTimeout(resolve, ms)); async function fetchUser(id) { return id == 2 ? null : {name: \"user\" + id}; } " +
             "async function load(id) { const user = await fetchUser(id); if (!user) throw Error(\"no user \" + id); return user.name; } " +
             "try { const names = await Promise.all([1, 3].map(load)); return names; } catch (e) { return e.message; } }", "[\"user1\", \"user3\"]"),

            // Timers are off unless the host turns them on.
            ("{ setTimeout(() => {}, 1); }", "ERROR Timers are turned off; the host can turn them on with EventLoop.UseTimers()"),
            ("{ return [typeof setTimeout, typeof clearTimeout]; }", "[\"function\", \"function\"]"),
        };

        private static readonly string[] invalid =
        {
            "async function* g() {}",
            "async => 1 => 2;",
            "class A { async *m() {} }",
            "await;",
        };

        public static IEnumerable<object[]> Programs => Cases(programs);
        public static IEnumerable<object[]> Invalid => invalid.Select(source => new object[] { source });

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));

        [Theory]
        [MemberData(nameof(Invalid))]
        public void DoesNotParse(string source) => Assert.Equal("ERROR Not complete", Run("{ " + source + " }"));

        private static readonly (string Source, string Expected)[] timerPrograms =
        {
            ("{ var log = []; setTimeout(() => log.push(\"timer\"), 0); Promise.resolve().then(() => log.push(\"job\")); log.push(\"sync\"); return log; }", "[\"sync\", \"job\", \"timer\"]"),
            ("{ return await new Promise(resolve => setTimeout(() => resolve(\"later\"), 5)); }", "later"),
            ("{ var log = []; setTimeout(() => log.push(2), 20); setTimeout(() => log.push(1), 5); setTimeout((a, b) => log.push(a + b), 10, \"x\", \"y\"); await new Promise(r => setTimeout(r, 30)); return log; }", "[1, \"xy\", 2]"),
            ("{ var log = []; var id = setTimeout(() => log.push(\"cancelled\"), 1); clearTimeout(id); await new Promise(r => setTimeout(r, 5)); return log; }", "[]"),
            ("{ var n = 0; var id; await new Promise(r => { id = setInterval(() => { if (++n == 3) { clearInterval(id); r(); } }, 1); }); return n; }", "3"),
            ("{ const sleep = ms => new Promise(r => setTimeout(r, ms)); var log = []; async function tick(name, ms) { await sleep(ms); log.push(name); } await Promise.all([tick(\"slow\", 15), tick(\"fast\", 1)]); return log; }", "[\"fast\", \"slow\"]"),
            ("{ setTimeout(() => { throw Error(\"from a timer\"); }, 1); }", "ERROR from a timer"),
        };

        public static IEnumerable<object[]> TimerPrograms => Cases(timerPrograms);

        [Theory]
        [MemberData(nameof(TimerPrograms))]
        public void RunsWithTimers(string source, string expected)
        {
            using (EventLoop.UseTimers())
                Assert.Equal(expected, Run(source));
        }

        /// <summary>A timer makes the program wait in real time, before Run returns.</summary>
        [Fact]
        public void TimersDelayTheProgram()
        {
            using IDisposable timers = EventLoop.UseTimers();
            Context context = new Context();
            context.Add("log", new ListValue(new List<IValue>()));
            Stopwatch watch = Stopwatch.StartNew();
            Interpreter.Run("{ setTimeout(() => log.push(\"done\"), 50); }", context);
            Assert.True(watch.ElapsedMilliseconds >= 45, $"Took {watch.ElapsedMilliseconds} ms");
            Assert.Equal("[\"done\"]", context["log"].ToString());
        }

        /// <summary>The host can call an async function itself, and run its jobs with <see cref="EventLoop.RunPendingJobs"/>.</summary>
        [Fact]
        public void HostRunsJobs()
        {
            Context context = new Context();
            Interpreter.Run("{ var f = async x => (await x) * 2; host = f; }", WithHost(context));
            IFunction f = (IFunction)context["host"];
            PromiseValue promise = (PromiseValue)f.Call(UndefinedValue.Instance, new IValue[] { new IntegerValue(21) });
            Assert.True(promise.IsPending, promise.ToString());
            EventLoop.RunPendingJobs();
            Assert.True(promise.IsFulfilled);
            Assert.Equal("42", promise.Result.ToString());
        }

        private static Context WithHost(Context context)
        {
            context.Add("host", UndefinedValue.Instance);
            return context;
        }
    }
}
