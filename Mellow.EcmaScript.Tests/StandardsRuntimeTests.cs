using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests;

public class StandardsRuntimeTests
{
    [Fact]
    public void ParsedScriptsShareBindingsAndIntrinsicsWithinTheirRealm()
    {
        EcmaScriptRuntime runtime = new();
        ScriptRoot script = Parser.Parse<ScriptRoot>(
            "var count = 1; let step = 2; Array.prototype.mark = 42; function next() { return count += step; } next();");

        Assert.Equal(new IntegerValue(3), runtime.Execute(script));
        Assert.Equal(new IntegerValue(5), runtime.Execute("globalThis.next();"));
        Assert.Equal(new IntegerValue(5), runtime.Execute("globalThis.count;"));
        Assert.IsType<UndefinedValue>(runtime.Execute("globalThis.step;"));
        Assert.Equal(new IntegerValue(42), runtime.Execute("[].mark;"));
        Assert.IsType<UndefinedValue>(new EcmaScriptRuntime().Execute("[].mark;"));
    }

    [Fact]
    public void ExhaustedRecursionThrowsACatchableRangeError()
    {
        EcmaScriptRuntime runtime = new();
        // The handler runs with the try statement's stack, and recursion works again afterwards.
        Assert.Equal(new StringValue("RangeError closed 100"), runtime.Execute("""
            function deep() { return deep(); }
            function count(n) { return n === 0 ? 0 : 1 + count(n - 1); }
            let name;
            try { deep(); } catch (error) { name = error.name; }
            let closed = false;
            const items = { [Symbol.iterator]() { return { next: () => ({ done: false }), return() { closed = true; return {}; } }; } };
            try { for (const item of items) deep(); } catch (error) { name += closed ? " closed" : " open"; }
            name + " " + count(100);
            """));
    }

    [Theory]
    [InlineData(1, "Array.from(it, deep)")]
    [InlineData("[1, 2]", "new (class extends Map { set() { deep(); } })(it)")]
    [InlineData(1, "new (class extends Set { add() { deep(); } })(it)")]
    [InlineData("[deepKey, 1]", "Object.fromEntries(it)")]
    [InlineData(1, "Map.groupBy(it, deep)")]
    [InlineData(1, "Iterator.from(it[Symbol.iterator]()).map(deep).next()")]
    [InlineData(1, "Iterator.from(it[Symbol.iterator]()).flatMap(deep).next()")]
    [InlineData(1, "Iterator.from(it[Symbol.iterator]()).reduce(deep, 0)")]
    [InlineData(1, "Iterator.from(it[Symbol.iterator]()).some(deep)")]
    [InlineData(1, "Promise.all.call(Object.assign(function (exec) { return new Promise(exec); }, { resolve: deep }), it).catch(() => {})")]
    public void BuiltinsCloseIteratorsAfterStackExhaustion(object value, string use)
    {
        // A .NET catch block runs before the frames above it unwind, so closing there had no stack left and the
        // iterator's return method never ran. V8 and SpiderMonkey close each iterator.
        Assert.Equal(new StringValue("true"), new EcmaScriptRuntime().Execute($$"""
            function deep() { return deep(); }
            const deepKey = { toString: deep };
            let closed = false;
            const it = { [Symbol.iterator]() { return { next: () => ({ done: false, value: {{value}} }), return() { closed = true; return {}; } }; } };
            try { {{use}}; } catch (error) { if (!(error instanceof RangeError)) throw error; }
            String(closed);
            """));
    }

    [Fact]
    public void PromisesAndAsyncFunctionsRejectAfterStackExhaustion()
    {
        // Rejections and resumptions that can run script code wait until the .NET catch block has unwound.
        EcmaScriptRuntime runtime = new();
        runtime.Execute("""
            var log = [];
            function deep() { return deep(); }
            function Recording(exec) { return new Promise((resolve, reject) => exec(resolve, reason => { log.push("try " + reason.name); reject(reason); })); }
            Promise.try.call(Recording, deep).catch(() => {});
            class Q extends Promise { constructor(exec) { super((res, rej) => exec(res, r => { log.push("reaction " + r.name); rej(r); })); } }
            Q.resolve(1).then(deep).catch(() => {});
            Promise.resolve({ then() { deep(); } }).catch(e => log.push("thenable " + e.name));
            (async function () { await { get then() { return deep(); } }; })().catch(e => log.push("await " + e.name));
            (async function* () { await { get then() { return deep(); } }; })().next().catch(e => log.push("agen " + e.name));
            """);
        runtime.RunPendingJobs();
        Assert.Equal(new StringValue("agen RangeError, await RangeError, reaction RangeError, thenable RangeError, try RangeError"),
            runtime.Execute("log.sort().join(', ')"));
    }

    [Fact]
    public void WeakCollectionEntriesNeitherKeepKeysAliveNorMakeCollectionQuadratic()
    {
        // Keys hold their entries, so a value that refers to its key doesn't keep it alive, and a chain of entries is
        // marked in one pass. With a ConditionalWeakTable each entry was a dependent handle, and collecting a chain of
        // 20,000 took about 100 seconds.
        EcmaScriptRuntime runtime = new();
        runtime.Execute("""
            var map = new WeakMap(), set = new WeakSet(), keptKey = {}, kept = new WeakMap();
            kept.set(keptKey, { value: 1 });
            var refs = (() => {
                const key = {};
                map.set(key, { owner: key });
                set.add(key);
                const head = {};
                let link = head;
                for (let i = 0; i < 50000; i++) { const next = {}; map.set(link, next); link = next; }
                return [new WeakRef(key), new WeakRef(head)];
            })();
            """);
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"Collection took {watch.Elapsed}");
        Assert.Equal(new StringValue("true true 1"),
            runtime.Execute("refs.map(ref => ref.deref() === undefined).join(' ') + ' ' + kept.get(keptKey).value"));
    }

    [Fact]
    public void RecursionReachesAUsefulDepthOnAOneMegabyteStack()
    {
        // Debug builds keep every local on the stack, so only optimized builds measure the interpreter's frame sizes.
        if (BuildIsDebug) return;
        // The first recursion runs before tiered compilation optimizes anything. The hot interpreter methods are compiled
        // optimized from the start, and Completion stays small, so cold recursion reaches over 1,100 calls and over 550
        // through an if block. Before, it reached 188 and 89.
        string result = "";
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try { result = Run(); }
            catch (Exception error) { failure = error; }
        }, maxStackSize: 1 << 20);
        thread.Start();
        thread.Join();
        if (failure is not null) throw failure;
        Assert.StartsWith("true true ", result);

        static string Run() => new EcmaScriptRuntime().Execute("""
            let plain = 0, nested = 0;
            function f() { plain++; f(); }
            function g(n) { nested++; if (n > 0) { return g(n + 1) + 1; } return 0; }
            try { f(); } catch (error) { if (!(error instanceof RangeError)) throw error; }
            try { g(1); } catch (error) { if (!(error instanceof RangeError)) throw error; }
            (plain >= 800) + " " + (nested >= 400) + " " + plain + " " + nested;
            """).ToString()!;
    }

#if DEBUG
    private const bool BuildIsDebug = true;
#else
    private const bool BuildIsDebug = false;
#endif

    [Theory]
    [InlineData("if (true) function g() {}")]
    [InlineData("if (true) ; else function g() {}")]
    [InlineData("l: function g() {}")]
    [InlineData("l: m: function g() {}")]
    [InlineData("{ function g() {} function g() {} }")]
    [InlineData("switch (1) { case 1: function g() {} case 2: function g() {} }")]
    [InlineData("for (var i = 0 in {}) ;")]
    [InlineData("function h(a, a) {}")]
    [InlineData("var f = function eval() {};")]
    [InlineData("function* eval() {}")]
    public void FunctionDirectivesApplyStrictEarlyErrors(string body)
    {
        // V8 and SpiderMonkey agree: each is valid sloppy code and a SyntaxError under the enclosing function's directive.
        using IDisposable allow = Interpreter.AllowEval();
        EcmaScriptRuntime runtime = new();
        string quoted = body.Replace("\\", "\\\\").Replace("'", "\\'");
        Assert.Equal(new StringValue("ok SyntaxError SyntaxError"), runtime.Execute($$"""
            function parse(source) { try { Function(source); return "ok"; } catch (error) { return error.name; } }
            [parse('{{quoted}}'), parse("function outer() { 'use strict'; " + '{{quoted}}' + " }"),
             parse("'use strict'; " + '{{quoted}}')].join(" ");
            """));
    }

    [Theory]
    [InlineData("(function () { var before = typeof arguments; { function arguments() {} } return before + ' ' + typeof arguments; })()",
        "object function")]
    [InlineData("(function () { eval('0'); { function arguments() {} } return typeof arguments; })()", "function")]
    [InlineData("(function (arguments) { { function arguments() {} } return typeof arguments; })(1)", "number")]
    [InlineData("for (var named = function () {} in {}) ; named.name", "named")]
    [InlineData("for (var named = class {} in {}) ; named.name", "named")]
    [InlineData("{ function twice() { return 1; } function twice() { return 2; } } typeof twice", "undefined")]
    public void LegacyBlockFunctionsAndForInInitializersFollowAnnexB(string source, string expected)
    {
        // The duplicate case follows the published algorithm: replacing either declaration with a var would be an early
        // error, so neither is copied to the var scope. V8 and SpiderMonkey copy the last declaration instead.
        using IDisposable allow = Interpreter.AllowEval();
        Assert.Equal(new StringValue(expected), new EcmaScriptRuntime().Execute(source));
    }

    [Theory]
    [InlineData("Error", "")]
    [InlineData("TypeError", "")]
    [InlineData("AggregateError", "[], ")]
    public void ErrorConstructorsReadThePrototypeBeforeTheMessage(string constructor, string leading)
    {
        // OrdinaryCreateFromConstructor precedes ToString(message), InstallErrorCause and IterableToList(errors).
        Assert.Equal(new StringValue("prototype message cause"), new EcmaScriptRuntime().Execute($$"""
            const order = [];
            const target = new Proxy({{constructor}}, { get(target, key) { order.push(key); return target[key]; } });
            const message = { toString() { order.push("message"); return "text"; } };
            const options = { get cause() { order.push("cause"); } };
            Reflect.construct({{constructor}}, [{{leading}}message, options], target);
            order.join(" ");
            """));
    }

    [Theory]
    [InlineData("new AggregateError([1], 'm')", "message,errors")]
    [InlineData("new TypeError('m')", "message")]
    [InlineData("new Error()", "")]
    public void ErrorInstancesInheritTheirName(string construction, string expected)
    {
        // Instances have only message, cause and errors of their own besides the profile's stack property; name comes
        // from the prototype. AggregateError instances used to carry an own name.
        Assert.Equal(new StringValue(expected), new EcmaScriptRuntime().Execute(
            $"Reflect.ownKeys({construction}).filter(k => k !== 'stack').join()"));
    }

    [Fact]
    public void PromiseAnyRejectsWithAnAggregateErrorThatInheritsItsName()
    {
        EcmaScriptRuntime runtime = new();
        runtime.Execute("var keys; Promise.any([Promise.reject(1)]).catch(e => keys = Object.hasOwn(e, 'name') + ' ' + e.name);");
        runtime.RunPendingJobs();
        Assert.Equal(new StringValue("false AggregateError"), runtime.Execute("keys"));
    }

    [Theory]
    [InlineData("new Intl.DisplayNames('en', { type: 'currency' }).of('EUR')", "Euro")]
    [InlineData("new Intl.DisplayNames('en', { type: 'calendar' }).of('gregory')", "Gregorian Calendar")]
    [InlineData("new Intl.NumberFormat('en', { style: 'currency', currency: 'EUR', currencyDisplay: 'name' }).format(2)", "2.00 euros")]
    // CLDR currency spacing applies next to digits only.
    [InlineData("new Intl.NumberFormat('es-419', { style: 'currency', currency: 'JPY' }).format(NaN)", "JPYNaN")]
    [InlineData("new Intl.NumberFormat('es-419', { style: 'currency', currency: 'JPY' }).format(1)", "JPY 1")]
    public void DisplayNamesUseTheStandaloneCldrNames(string source, string expected)
    {
        EcmaScriptRuntime runtime = new();
        Assert.Equal(new StringValue(expected), runtime.Execute(source));
    }

    [Theory]
    // Arabic has no abbreviated Gregorian month names; the root locale's alias points to the wide names.
    [InlineData("new Intl.DateTimeFormat('ar-EG', { year: 'numeric', month: 'short', day: 'numeric', timeZone: 'UTC' }).format(0)", "١ يناير ١٩٧٠")]
    // The Chinese pattern for a short month is numeric (y年M月d日), so the month stays a number.
    [InlineData("new Intl.DateTimeFormat('zh-CN', { year: 'numeric', month: 'short', day: 'numeric', timeZone: 'UTC' }).format(0)", "1970年1月1日")]
    [InlineData("new Intl.DateTimeFormat('zh-CN', { year: 'numeric', month: 'short', day: 'numeric', timeZone: 'UTC' }).resolvedOptions().month", "numeric")]
    // German has no Islamic date patterns; the root locale's alias points to the generic calendar, whose patterns show the era.
    [InlineData("new Intl.DateTimeFormat('de-DE', { calendar: 'islamic-civil', dateStyle: 'medium', timeZone: 'UTC' }).format(0)", "22.10.1389 AH")]
    // The Japanese time pattern is H:mm:ss, with a one-digit hour.
    [InlineData("new Intl.DateTimeFormat('ja-JP', { timeStyle: 'medium', timeZone: 'UTC' }).format(0)", "0:00:00")]
    public void DateFormatsFollowTheSelectedCldrPattern(string source, string expected)
    {
        EcmaScriptRuntime runtime = new();
        Assert.Equal(new StringValue(expected), runtime.Execute(source));
    }

    [Fact]
    public void DeclarationConflictsLeaveTheGlobalEnvironmentIntact()
    {
        EcmaScriptRuntime runtime = new();
        runtime.Execute("let existing = 7;");
        ScriptRoot conflict = Parser.Parse<ScriptRoot>("var unrelated; var existing;");

        Assert.Equal("SyntaxError", Error(() => runtime.Execute(conflict)));
        Assert.False(Assert.IsType<BooleanValue>(runtime.Execute("'unrelated' in globalThis;")).Value);
        Assert.Equal(new IntegerValue(7), runtime.Execute("existing;"));
    }

    [Theory]
    [InlineData("{ typeof name; let name; }", "ReferenceError")]
    [InlineData("'use strict'; absent = 1;", "ReferenceError")]
    [InlineData("const value = 1; value = 2;", "TypeError")]
    [InlineData("const obj = { get x() { throw new TypeError(); } }; obj.x;", "TypeError")]
    public void RuntimeErrorsUseScriptErrorTypes(string source, string expected)
    {
        EcmaScriptRuntime runtime = new();
        ScriptRoot script = Parser.Parse<ScriptRoot>(source);
        Assert.Equal(expected, Error(() => runtime.Execute(script)));
    }

    [Theory]
    [InlineData("var x = 1; { let x = 3; } x;", 1)]
    [InlineData("first(); function first() { return 1; } function first() { return 2; }", 2)]
    [InlineData("let f; { let n = 2; f = () => ++n; } f(); f();", 4)]
    [InlineData("var n = 0; try { throw 2; } catch (err) { n = err; } finally { n += 3; } n;", 5)]
    [InlineData("function f() { try { return 4; } finally { return 6; } } f();", 6)]
    [InlineData("var obj = { value: 7, method() { return this.value; } }; (obj.method)();", 7)]
    [InlineData("function f(a) { arguments[0] = 8; return a; } f(1);", 8)]
    [InlineData("function f(a = 9) { arguments[0] = 1; return a; } f(undefined);", 9)]
    [InlineData("function F() { this.value = new.target === F ? 10 : 0; } new F().value;", 10)]
    [InlineData("let obj = { x: 11 }; let key = { toString() { return 'x'; } }; obj[key];", 11)]
    [InlineData("let assigned = 0; let { n = 12 } = {}; ({ n: assigned } = { n }); assigned;", 12)]
    [InlineData("let f; for (let i = 13; i < 14; i++) { f = () => i; } f();", 13)]
    [InlineData("function C() {} let x = new C(); (x instanceof C && C instanceof Function) ? 14 : 0;", 14)]
    [InlineData("let proxy = new Proxy({}, {}); proxy.x = 15; proxy.x;", 15)]
    [InlineData("let sum = 0; for (const value of [5, 11]) sum += value; sum;", 16)]
    [InlineData("function f(a) { a = 17; Object.defineProperty(arguments, '0', { writable: false }); a = 0; return arguments[0]; } f(1);", 17)]
    [InlineData("function f(a, b) { return this.x + a + b; } Reflect.apply(f, { x: 5 }, { 0: 6, 1: 7, length: 2 });", 18)]
    [InlineData("class A { constructor(n) { this.x = n; } } class B extends A { #inc = 1; read() { return this.x + this.#inc; } } new B(18).read();", 19)]
    [InlineData("class A { get value() { return this.x; } } class B extends A { x = 20; get value() { return super.value; } } new B().value;", 20)]
    [InlineData("let C = class { static #x = 20; static { this.#x++; } static get x() { return this.#x; } }; C.x;", 21)]
    [InlineData("Array.prototype[Symbol.iterator] = function* () { yield 22; }; let [value] = [0]; value;", 22)]
    [InlineData("let env = { value: 0 }; with (env) { var value = delete env.value ? 23 : 0; } env.value;", 23)]
    [InlineData("let result; Object.defineProperty(Number.prototype, 'x', { set(value) { 'use strict'; if (this === 1) result = value; } }); (1).x = 24; result;", 24)]
    [InlineData("'use strict'; const even = n => n ? odd(n - 1) : 25; const odd = n => n ? even(n - 1) : 0; even(10000);", 25)]
    [InlineData("'use strict'; function f() { try { return (() => { throw 26; })(); } catch (e) { return e; } } f();", 26)]
    [InlineData("'use strict'; function f(n) { return n ? next.call(null, n - 1) : 27; } let next = new Proxy(f.bind(null), {}); f(10000);", 27)]
    [InlineData("'use strict'; function f(n) { return n ? f.apply(null, [n - 1]) : 28; } f(10000);", 28)]
    [InlineData("let n = 0; let a = { [Symbol.iterator]() { return { next() { return { value: 1 }; }, return() { ++n; throw 29; } }; } }; try { for (const x of a) throw 30; } catch (e) { if (e === 30) n += e; } n;", 31)]
    [InlineData("let n = 0; let a = { [Symbol.iterator]() { return { next() { throw 0; }, return() { ++n; return {}; } }; } }; let [] = a; n;", 1)]
    public void EvaluatesParsedStatementsAndExpressions(string source, long expected) =>
        Assert.Equal(new IntegerValue(expected), new EcmaScriptRuntime().Execute(source));

    [Fact]
    public void EvalAndFunctionConstructorUseTheirOwnParseGoals()
    {
        EcmaScriptRuntime runtime = new();
        using IDisposable allow = Interpreter.AllowEval();
        IValue result = runtime.Execute("""
            var value = 1;
            function run() {
                let value = 2;
                eval("var introduced = 3; value = 4;");
                let indirect = eval;
                return value + introduced + indirect("value") + Function("return value")();
            }
            run();
            """);

        Assert.Equal(new IntegerValue(9), result);
        Assert.Equal("SyntaxError", Error(() => runtime.Execute("eval('return 1');")));
        Assert.Equal("SyntaxError", Error(() => runtime.Execute("Function('a = 1', '\"use strict\";');")));
        Assert.Equal("ReferenceError", Error(() => runtime.Execute("function f() { 'use strict'; eval('var hidden = 1'); return hidden; } f();")));
        Assert.Equal("SyntaxError", Error(() => runtime.Execute("function f(p = eval('var arguments = 1')) {} f();")));
        Assert.True(Assert.IsType<BooleanValue>(runtime.Execute("let s = new String('1'); eval(s) === s && s instanceof String && s.valueOf() === '1';")).Value);
    }

    [Theory]
    [InlineData("let a = [1, , undefined]; delete a[0]; a.length === 3 && !(0 in a) && !(1 in a) && 2 in a;")]
    [InlineData("let a = Array(2); a['2'] = 3; Object.keys(a).join(',') === '2';")]
    [InlineData("let obj = { 10: 0, b: 0, 2: 0, a: 0 }; Reflect.ownKeys(obj).join(',') === '2,10,b,a';")]
    [InlineData("let { make = () => 0 } = {}; let [C = class {}] = []; make.name === 'make' && C.name === 'C';")]
    [InlineData("""
        let prior;
        let receiver = {
            tag(text, value) {
                let same = prior === undefined || prior === text;
                prior = text;
                return same && this === receiver && text[0] === 'a\n' && text.raw[0] === 'a\\n' &&
                    value === 1 && text[1] === 'b' && Object.isFrozen(text) && Object.isFrozen(text.raw);
            }
        };
        function run() { return receiver.tag`a\n${1}b`; }
        run() && run();
        """)]
    [InlineData("let a = [, , undefined]; a.name = 1; let keys = []; for (let k in a) keys.push(k); keys.join(',') === '2,name';")]
    [InlineData("let o = Object.create({ b: 1, c: 2 }); o.a = 1; Object.defineProperty(o, 'b', { value: 0 }); let keys = []; for (let k in o) keys.push(k); keys.join(',') === 'a,c';")]
    [InlineData("let o = { a: 1, b: 2 }; let keys = []; for (let k in o) { keys.push(k); delete o.b; o.c = 3; } keys.join(',') === 'a';")]
    [InlineData("let d = new Date(0); d.x = 1; let keys = []; for (let k in d) keys.push(k); keys.join(',') === 'x';")]
    [InlineData("let p = new Proxy({}, { ownKeys() { return ['x']; }, getOwnPropertyDescriptor() { return { enumerable: true, configurable: true }; } }); let keys = []; for (let k in p) keys.push(k); keys.join(',') === 'x';")]
    [InlineData("let proxy = new Proxy({}, { set() { return false; } }); proxy.x = 1; Reflect.set(proxy, 'x', 2) === false;")]
    [InlineData("let obj = { get a() { return this.x; } }; Reflect.get(obj, 'a', { x: 42 }) === 42;")]
    [InlineData("let f = (x) => x; f.name === 'f' && f.toString() === '(x) => x';")]
    [InlineData("let arr = [, 2].map(x => x + 1); !(0 in arr) && arr[1] === 3;")]
    [InlineData("let obj = {}; let d = Object.create({ enumerable: true }); Object.defineProperty(obj, 'x', d); 'x' in obj && Object.keys(obj)[0] === 'x';")]
    [InlineData("let obj = Object.freeze({ x: 1 }); Reflect.defineProperty(obj, 'x', { value: 1 }) && !Reflect.defineProperty(obj, 'x', { value: 2 });")]
    [InlineData("class C { #x; has(obj) { return #x in obj; } } let instance = new C(); instance.has(instance) && !instance.has({});")]
    [InlineData("class A {} class B extends A { constructor() { let getThis = () => this; super(); this.self = getThis(); } } let b = new B(); b.self === b;")]
    [InlineData("let n = 0; let obj = { valueOf() { ++n; return 1n; } }; obj * 2n === 2n && n === 1;")]
    [InlineData("let x = { valueOf() { return 1n; } }; x++ === 1n && x === 2n;")]
    [InlineData("!(NaN < 0) && !(NaN >= 0) && '2' < 3 && !(1n < '2.5');")]
    [InlineData("Number('\uFEFF 0b110') === 6 && Number('\u008512') !== 12;")]
    [InlineData("let a = Array(4294967295); a[4294967294] = 1; a[4294967295] = 2; a.length === 4294967295 && Reflect.ownKeys(a).join(',') === '4294967294,length,4294967295';")]
    [InlineData("let a = []; Object.defineProperty(a, '2', { value: 1 }); a.length === 3 && !(1 in a) && !a.propertyIsEnumerable('2') && !Reflect.set(a, '2', 3);")]
    [InlineData("let a = [0, 1, 2, 3]; Object.defineProperty(a, '2', { configurable: false }); !Reflect.defineProperty(a, 'length', { value: 1, writable: false }) && a.length === 3 && !(3 in a) && !Reflect.set(a, '3', 4);")]
    [InlineData("let a = []; Object.defineProperty(a, 'length', { writable: false }); let receiver = []; Reflect.set(a, 'x', 1, receiver) && receiver.x === 1 && !('x' in a) && !Reflect.set(a, '0', 1);")]
    [InlineData("let a = Array(2); a.push(5); a.unshift(1); a.length === 4 && a.shift() === 1 && !(0 in a) && a.pop() === 5 && a.length === 2;")]
    [InlineData("let a = [1, , 3]; let removed = a.splice(0, 2, 4); removed.length === 2 && !(1 in removed) && a.join(',') === '4,3';")]
    [InlineData("let a = []; Object.defineProperty(a, '0', { get() { return this.y; }, configurable: true }); Reflect.get(a, '0', { y: 5 }) === 5 && Reflect.deleteProperty(a, '0') && a.length === 1;")]
    [InlineData("var g = 0; if (true) function g() { return 3; } g() === 3;")]
    [InlineData("function f(g) { { function g() { return 3; } } return g; } f(2) === 2;")]
    [InlineData("'use strict'; { function g() {} } typeof g === 'undefined';")]
    [InlineData("let a = { 0: 1, length: 1 }; Array.prototype.push.call(a, 2) === 2 && a[1] === 2 && a.length === 2;")]
    [InlineData("Array.isArray(Array.prototype) && Object.getPrototypeOf([]) === Array.prototype && Array.prototype.length === 0;")]
    [InlineData("let a = [1, 2]; a.constructor = { [Symbol.species]: function(n) { this.count = n; } }; let b = a.splice(0, 1); b.count === 1 && b[0] === 1;")]
    [InlineData("let ran = false; let a = { get x() { ran = true; } }; Object.keys(a)[0] === 'x' && !ran;")]
    [InlineData("let s = Symbol(); let a = Object.assign([], { [s]: 5 }); Object.getOwnPropertySymbols(a)[0] === s && a[s] === 5;")]
    [InlineData("let original = { x: 19 }; let record; let handler = { get get() { record.revoke(); return function (target, key) { return target[key]; }; } }; record = Proxy.revocable(original, handler); record.proxy.x === 19;")]
    [InlineData("Object.getOwnPropertyDescriptor(Reflect.set, 'length').value === 3 && Reflect.ownKeys(Reflect.set)[0] === 'length';")]
    [InlineData("let target = { x: 1 }; let proxy = new Proxy(target, {}); Object.freeze(proxy); Object.isFrozen(proxy) && !Reflect.set(target, 'x', 2);")]
    [InlineData("!Reflect.setPrototypeOf(Object.prototype, {}) && Reflect.setPrototypeOf(Object.prototype, null);")]
    [InlineData("let s = Symbol('key'); let object = [].sort.call(s); object instanceof Symbol && object.valueOf() === s && object.description === 'key';")]
    [InlineData("let object = [].sort.call(9n); object instanceof BigInt && object.valueOf() === 9n;")]
    [InlineData("function outer() { let before = Object.prototype.toString.call(arguments); { function arguments() {} } return before + ' ' + typeof arguments; } outer() === '[object Arguments] function';")]
    [InlineData("let order = ''; let key = { toString() { order += 'key'; return 'x'; } }; let a = {}; a[key] = (order += 'rhs', 1); order === 'rhskey' && a.x === 1;")]
    [InlineData("let a = new Uint8Array([2]); Object.defineProperty(a, '0', { value: 258 }); a.extra = 3; let d = Object.getOwnPropertyDescriptor(a, '0'); d.value === 2 && d.configurable && d.writable && d.enumerable && !Reflect.deleteProperty(a, '0') && Object.keys(a).join(',') === '0,extra';")]
    [InlineData("let err = Error('example', Object.create({ cause: undefined })); Object.defineProperty(err, 'value', { value: 2, enumerable: true }); let clone = Object.assign({}, err); err.hasOwnProperty('cause') && !err.hasOwnProperty('name') && Object.keys(clone).join(',') === 'value' && clone.value === 2;")]
    [InlineData("let generator = f(); function* f() { try { yield 1; } finally { yield 2; } } generator.next().value === 1 && generator.return(3).value === 2 && generator.next().value === 3;")]
    public void ScriptAndReflectionUseTheSamePropertySemantics(string source) =>
        Assert.True(Assert.IsType<BooleanValue>(new EcmaScriptRuntime().Execute(source)).Value);

    [Theory]
    [InlineData("new Proxy(Object.freeze({ x: 1 }), { get() { return 2; } }).x;")]
    [InlineData("'x' in new Proxy(Object.freeze({ x: 1 }), { has() { return false; } });")]
    [InlineData("Reflect.ownKeys(new Proxy({}, { ownKeys() { return ['x', 'x']; } }));")]
    [InlineData("Reflect.deleteProperty(new Proxy(Object.freeze({ x: 1 }), { deleteProperty() { return true; } }), 'x');")]
    [InlineData("Reflect.defineProperty(new Proxy({}, { defineProperty() { return true; } }), 'x', { configurable: false });")]
    [InlineData("Object.getOwnPropertyDescriptor(new Proxy({}, { getOwnPropertyDescriptor() { return {}; } }), 'x');")]
    [InlineData("(() => {}).bind(null).caller;")]
    public void ProxyInvariantViolationsAreTypeErrors(string source) =>
        Assert.Equal("TypeError", Error(() => new EcmaScriptRuntime().Execute(source)));

    [Fact]
    public void OwnKeyEnumerationUsesPropertyStoresOnBuiltInInstances()
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute("""
            const symbol = Symbol('extra');
            const targetValues = [
                new Map(), new Set(), new WeakMap(), new WeakSet(), new WeakRef({}),
                new FinalizationRegistry(() => {}), new ArrayBuffer(2), new SharedArrayBuffer(2),
                new DataView(new ArrayBuffer(2))
            ];
            function hasExpectedKeys(keys) {
                return keys.length === 3 && keys[0] === 'shown' && keys[1] === 'hidden' && keys[2] === symbol;
            }
            targetValues.every(target => {
                target.shown = 1;
                Object.defineProperty(target, 'hidden', { value: 2 });
                target[symbol] = 3;
                const plainProxy = new Proxy(target, {});
                const hidingProxy = new Proxy(target, { ownKeys() { return ['shown', symbol]; } });
                let error;
                try { Reflect.ownKeys(hidingProxy); } catch (caught) { error = caught; }
                return hasExpectedKeys(Reflect.ownKeys(target)) && hasExpectedKeys(Reflect.ownKeys(plainProxy)) &&
                    Object.keys(target).join(',') === 'shown' && Object.getOwnPropertySymbols(target)[0] === symbol &&
                    JSON.stringify(target) === '{"shown":1}' && Object.assign({}, target)[symbol] === 3 &&
                    error instanceof TypeError;
            });
            """));
    }

    [Fact]
    public void ProxyOwnKeysValidatesEachTypeBeforeReadingTheNextElement()
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute("""
            const marker = {};
            const target = new Proxy({}, { isExtensible() { throw 'target checked'; } });
            function observe(first, second) {
                let reads = '';
                const proxy = new Proxy(target, { ownKeys() {
                    return { get length() { reads += 'l'; return 3; },
                        get 0() { reads += '0'; return first; },
                        get 1() { reads += '1'; return second; },
                        get 2() { reads += '2'; throw marker; } };
                }});
                let caught;
                try { Reflect.ownKeys(proxy); } catch (error) { caught = error; }
                return [reads, caught];
            }
            const invalid = observe(0, 'b'), duplicate = observe('a', 'a');
            invalid[0] === 'l0' && invalid[1] instanceof TypeError &&
                duplicate[0] === 'l012' && duplicate[1] === marker;
            """));
    }

    [Fact]
    public void DirectEvalUsesClassReferencesAndPrivateNames()
    {
        EcmaScriptRuntime runtime = new();
        using IDisposable allow = Interpreter.AllowEval();
        Assert.Equal(new IntegerValue(9), runtime.Execute("""
            class Base { get value() { return 4; } }
            class Derived extends Base {
                #secret = 5;
                constructor() { eval('super()'); }
                get() { return eval('super.value + this.#secret'); }
            }
            new Derived().get();
            """));
    }

    [Fact]
    public void BuiltinPrototypeMethodsAndObjectsBelongToTheirDefiningRealm()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime foreign = new();
        runtime.GlobalObject.DefineOwn(new StringValue("other"), foreign.GlobalObject);
        Assert.Equal(BooleanValue.True, runtime.Execute("""
            const foreignArray = other.Array.prototype.with.call([1, 2], 0, 3);
            let caught, proxyError, symbolError, bigintError;
            try { other.Array.prototype.toSorted.call([1], false); } catch (error) { caught = error; }
            try { new other.Proxy(0, {}); } catch (error) { proxyError = error; }
            try { other.Symbol.prototype.toString.call(0); } catch (error) { symbolError = error; }
            try { other.BigInt.prototype.toString.call(1n, 37); } catch (error) { bigintError = error; }
            const revocable = other.Proxy.revocable({}, {});
            const arraySpecies = Object.getOwnPropertyDescriptor(Array, Symbol.species).get;
            const foreignSpecies = Object.getOwnPropertyDescriptor(other.Array, Symbol.species).get;
            foreignArray[0] === 3 && Object.getPrototypeOf(foreignArray) === other.Array.prototype &&
                caught instanceof other.TypeError && !(caught instanceof TypeError) &&
                Array.prototype.values !== other.Array.prototype.values &&
                other.Array.prototype[Symbol.iterator] === other.Array.prototype.values &&
                other.Object.prototype.hasOwnProperty !== Object.prototype.hasOwnProperty &&
                other.Number.prototype.toFixed !== Number.prototype.toFixed &&
                other.Boolean.prototype.valueOf !== Boolean.prototype.valueOf &&
                arraySpecies !== foreignSpecies &&
                Math !== other.Math && Math.abs !== other.Math.abs &&
                Object.getPrototypeOf(other.Math) === other.Object.prototype &&
                Reflect !== other.Reflect && Reflect.get !== other.Reflect.get &&
                Object.getPrototypeOf(other.Reflect) === other.Object.prototype &&
                other.Proxy !== Proxy && proxyError instanceof other.TypeError &&
                Object.getPrototypeOf(revocable) === other.Object.prototype &&
                Object.getPrototypeOf(revocable.revoke) === other.Function.prototype &&
                other.Symbol.prototype.toString !== Symbol.prototype.toString &&
                other.BigInt.prototype.toString !== BigInt.prototype.toString &&
                symbolError instanceof other.TypeError && bigintError instanceof other.RangeError &&
                Object.getPrototypeOf(other.eval) === other.Function.prototype;
            """));
    }

    [Fact]
    public void ArrayBuiltinAliasesKeepTheOriginalMethodsInTheirRealm()
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute("""
            const values = Array.prototype.values;
            const toString = Array.prototype.toString;
            const typedArrays = Object.getPrototypeOf(Uint8Array.prototype);
            Array.prototype.values = function replaced() {};
            Array.prototype.toString = function replaced() {};
            function mapped(a) { return arguments[Symbol.iterator]; }
            function unmapped() { 'use strict'; return arguments[Symbol.iterator]; }
            Array.prototype[Symbol.iterator] === values && mapped(1) === values &&
                unmapped() === values && typedArrays.toString === toString;
            """));
    }

    [Fact]
    public void DynamicFunctionCoercesArgumentsBeforeTheHostChecksCompilation()
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute("""
            const marker = {};
            let trace = '';
            const parameter = { toString() { trace += 'parameter;'; return 'x'; } };
            const body = { toString() { trace += 'body;'; throw marker; } };
            let conversionError, policyError;
            try { Function(parameter, body); } catch (error) { conversionError = error; }
            try { Function(parameter, 'return x;'); } catch (error) { policyError = error; }
            conversionError === marker && policyError instanceof EvalError &&
                trace === 'parameter;body;parameter;' && eval(42) === 42;
            """));
    }

    [Fact]
    public void SuperCallResolvesConstructorBeforeArgumentsAndChecksItAfterwards()
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute("""
            class Base { constructor() { this.fromBase = true; } }
            class ChangesPrototype extends Base {
                constructor() { super(Object.setPrototypeOf(ChangesPrototype, null)); }
            }
            class ThrowsInArgument extends Base {
                constructor() { super((() => { throw 23; })()); }
            }
            Object.setPrototypeOf(ThrowsInArgument, Math.sin);
            let caught;
            try { new ThrowsInArgument(); } catch (error) { caught = error; }
            new ChangesPrototype().fromBase && caught === 23;
            """));
    }

    [Fact]
    public void SuperCallKeepsItsConstructorAcrossSuspendedArguments()
    {
        EcmaScriptRuntime runtime = new();
        runtime.Execute("""
            class Base { constructor(value) { this.value = value; } }
            class Derived extends Base {
                constructor() { return (async () => super(await 42))(); }
            }
            let result;
            new Derived().then(object => { result = object.value; });
            Object.setPrototypeOf(Derived, null);
            """);
        Assert.Equal(new IntegerValue(42), runtime.Execute("result"));
    }

    [Fact]
    public void ResumableFunctionsKeepTheirLexicalEnvironment()
    {
        EcmaScriptRuntime runtime = new();
        runtime.Execute("""
            let captured = 3;
            let results = [];
            async function f() { return (await captured) + 1; }
            async function* g() { yield await (captured + 2); }
            f().then(value => results.push(value));
            g().next().then(step => results.push(step.value));
            """);

        Assert.Equal(new StringValue("4,5"), runtime.Execute("results.join(',');"));
    }

    [Fact]
    public void BorrowedGeneratorMethodsUseTheRealmOfEachOperation()
    {
        EcmaScriptRuntime runtime = new();
        EcmaScriptRuntime foreign = new();
        foreign.Execute("""
            function* syncGenerator() { yield 1; return 2; }
            async function* asyncGenerator() { yield 1; return 2; }
            async function* emptyGenerator() {}
            """);
        runtime.GlobalObject.DefineOwn(new StringValue("other"), foreign.GlobalObject);
        runtime.Execute("""
            const sync = other.syncGenerator();
            const next = (function* () {})().next;
            const foreignNext = sync.next;
            let syncError, errorToString, reentrantError;
            try { foreignNext.call({}); } catch (error) { syncError = error; }
            try { other.Error.prototype.toString.call(0); } catch (error) { errorToString = error; }
            const running = (function* () {
                try { foreignNext.call(running); } catch (error) { reentrantError = error; }
            })();
            running.next();
            const samePrototype = (value, prototype) => Object.getPrototypeOf(value) === prototype;
            const syncChecks = next !== foreignNext && syncError instanceof other.TypeError &&
                errorToString instanceof other.TypeError && reentrantError instanceof other.TypeError &&
                samePrototype(next.call(sync), other.Object.prototype) &&
                samePrototype(next.call(sync), Object.prototype) &&
                samePrototype(foreignNext.call(sync), other.Object.prototype);
            const asyncGen = other.asyncGenerator();
            const asyncNext = (async function* () {})().next;
            const foreignAsyncNext = asyncGen.next;
            const first = asyncNext.call(asyncGen);
            const invalid = foreignAsyncNext.call({});
            const empty = asyncNext.call(other.emptyGenerator());
            let asyncChecks = false, invalidChecks = false, emptyChecks = false;
            invalid.catch(error => { invalidChecks = error instanceof other.TypeError; });
            empty.then(result => { emptyChecks = result.done && samePrototype(result, Object.prototype); });
            first.then(yielded => asyncNext.call(asyncGen).then(returned =>
                asyncNext.call(asyncGen).then(done => {
                    asyncChecks = asyncNext !== foreignAsyncNext &&
                        samePrototype(first, Promise.prototype) &&
                        samePrototype(invalid, other.Promise.prototype) &&
                        samePrototype(yielded, other.Object.prototype) &&
                        samePrototype(returned, other.Object.prototype) &&
                        samePrototype(done, Object.prototype);
                })));
            """);
        Assert.Equal(BooleanValue.True, runtime.Execute("syncChecks && asyncChecks && invalidChecks && emptyChecks;"));
    }

    private static string Error(Action action) => Assert.IsType<ErrorValue>(Assert.ThrowsAny<ScriptException>(action).Value).Name;
}
