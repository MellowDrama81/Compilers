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
    [InlineData("function outer() { { function arguments() {} } return Object.prototype.toString.call(arguments); } outer() === '[object Arguments]';")]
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

    private static string Error(Action action) => Assert.IsType<ErrorValue>(Assert.ThrowsAny<ScriptException>(action).Value).Name;
}
