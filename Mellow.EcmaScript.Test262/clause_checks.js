// Checks for clauses that no Test262 file names. Each check names its clause anchor; map_clauses.py runs them in the
// standards runtime and records the clause as checked when its function returns without throwing.
var clauseChecks = [];
function clause(anchor, check) { clauseChecks.push([anchor, check]); }
function same(actual, expected, what) {
    if (!Object.is(actual, expected)) throw new Error((what || "value") + ": " + String(actual) + " !== " + String(expected));
}
function ok(condition, what) { if (!condition) throw new Error(what || "check failed"); }
function throwsType(type, f, what) {
    try { f(); } catch (e) { if (e instanceof type) return; throw new Error((what || "error") + ": " + e); }
    throw new Error((what || "error") + ": no exception");
}
function syntaxError(source, what) { throwsType(SyntaxError, function () { Function(source); }, what || source); }
function parses(source) { Function(source); }
function data(object, key, value, writable, enumerable, configurable) {
    var d = Object.getOwnPropertyDescriptor(object, key);
    ok(d && "value" in d, String(key) + " is a data property");
    if (value !== undefined) same(d.value, value, String(key));
    same(d.writable, writable, String(key) + " writable");
    same(d.enumerable, enumerable, String(key) + " enumerable");
    same(d.configurable, configurable, String(key) + " configurable");
}
function noOwnKeys(object, what) { same(Reflect.ownKeys(object).length, 0, (what || "") + " own keys"); }
function inherits(object, prototype, what) { same(Object.getPrototypeOf(object), prototype, (what || "") + " prototype"); }

var GeneratorFunction = Object.getPrototypeOf(function* () {}).constructor;
var AsyncGeneratorFunction = Object.getPrototypeOf(async function* () {}).constructor;
var AsyncFunction = Object.getPrototypeOf(async function () {}).constructor;
var TypedArray = Object.getPrototypeOf(Int8Array);
var IteratorHelperPrototype = Object.getPrototypeOf([1].values().map(function (x) { return x; }));
var WrapForValidIteratorPrototype = Object.getPrototypeOf(Iterator.from({ next: function () { return { done: true }; } }));
var SegmentIteratorPrototype = Object.getPrototypeOf(new Intl.Segmenter().segment("ab")[Symbol.iterator]());

// 7 Abstract operations
clause("sec-runtime-semantics-mv-for-stringintegerliteral", function () {
    same(BigInt("0x1F"), 31n); same(BigInt(" 12\n"), 12n); same(BigInt(""), 0n); same(BigInt("0b101"), 5n);
    same(BigInt("-12"), -12n); throwsType(SyntaxError, function () { BigInt("-0o17"); });
    throwsType(SyntaxError, function () { BigInt("1.5"); });
    throwsType(SyntaxError, function () { BigInt("-0x1"); });
});
clause("sec-SetterThatIgnoresPrototypeProperties", function () {
    var setter = Object.getOwnPropertyDescriptor(Iterator.prototype, "constructor").set;
    throwsType(TypeError, function () { setter.call(Iterator.prototype, 1); }, "home object");
    throwsType(TypeError, function () { setter.call(1, 1); }, "primitive receiver");
    var child = Object.create(Iterator.prototype);
    child.constructor = 5;
    data(child, "constructor", 5, true, true, true);
    child.constructor = 6;
    same(child.constructor, 6);
});

// 9 Environments and this
clause("sec-declarative-environment-records-getthisbinding", function () {
    var o = { f: function () { return (() => this)(); } };
    same(o.f(), o);
    throwsType(ReferenceError, function () {
        new (class extends Object { constructor() { this.x = 1; super(); } })();
    }, "uninitialized this");
});
clause("sec-resolvethisbinding", function () {
    same((function () { "use strict"; return this; }).call(5), 5);
    same((function () { return typeof this; }).call(5), "object");
    same(eval("this"), globalThis);
});

// 10 Ordinary objects
clause("sec-ordinary-object-internal-methods-and-internal-slots-getprototypeof", function () {
    var p = {}; same(Object.getPrototypeOf(Object.create(p)), p);
});
clause("sec-ordinarygetprototypeof", function () { same(Reflect.getPrototypeOf(Object.create(null)), null); });
clause("sec-ordinary-object-internal-methods-and-internal-slots-setprototypeof-v", function () {
    var a = {}, b = Object.create(a);
    same(Reflect.setPrototypeOf(a, b), false, "cycle");
    same(Reflect.setPrototypeOf(Object.preventExtensions({}), {}), false, "non-extensible");
    var frozen = Object.preventExtensions(Object.create(a));
    same(Reflect.setPrototypeOf(frozen, a), true, "same prototype");
});
clause("sec-ordinarysetprototypeof", function () {
    // The cycle check stops at a proxy.
    var target = {}, proxy = new Proxy(Object.create(null), {});
    var o = Object.create(proxy);
    same(Reflect.setPrototypeOf(Object.getPrototypeOf(o), o), true);
    same(Reflect.setPrototypeOf(target, null), true);
});
clause("sec-ordinary-object-internal-methods-and-internal-slots-isextensible", function () {
    var o = {}; same(Object.isExtensible(o), true); Object.preventExtensions(o); same(Object.isExtensible(o), false);
});
clause("sec-ordinaryisextensible", function () { same(Reflect.isExtensible(Object.seal({})), false); });
clause("sec-isarraybufferviewoutofbounds", function () {
    var buffer = new ArrayBuffer(8, { maxByteLength: 16 });
    var view = new Uint8Array(buffer, 4, 4), dv = new DataView(buffer, 4, 4);
    buffer.resize(6);
    same(view.length, 0); same(view.byteOffset, 0);
    throwsType(TypeError, function () { return dv.byteLength; });
    buffer.resize(8);
    same(view.length, 4); same(dv.byteLength, 4);
});

// 12 Lexical grammar
clause("sec-identifier-names", function () {
    same(Function("var \\u0061b = 2; return ab;")(), 2);
    same(Function("var \\u{62}c = 3; return bc;")(), 3);
    same(Function("var ℘ = 1, ゛= 2; return ℘ + ゛;")(), 3);
});
clause("sec-identifier-names-static-semantics-early-errors", function () {
    syntaxError("var \\u0030x;"); syntaxError("var a\\u002Db;"); syntaxError("var \\u{2F};");
    syntaxError("var v\\u0061r;"); syntaxError("var \\u0076ar = 1;");
});
clause("sec-static-semantics-mv", function () {
    same(0x10, 16); same(1_000_000, 1000000); same(0b1010, 10); same(0o17, 15); same(.5e1, 5);
    same(0.1000000000000000055511151231257827, 0.1); same(9007199254740993, 9007199254740992);
});
clause("sec-string-literals-early-errors", function () {
    syntaxError("'use strict'; '\\08';"); syntaxError("'use strict'; '\\1';"); syntaxError("'use strict'; '\\8';");
    parses("'\\0';"); same(Function("return '\\8'")(), "8");
});
clause("sec-examples-of-automatic-semicolon-insertion", function () {
    syntaxError("{ 1 2 } 3"); parses("{ 1\n2 } 3"); syntaxError("for (a; b\n)"); same(Function("return\n1 + 2")(), undefined);
    var a = 1, b = 2; Function("a = b\n++c")
    syntaxError("if (a > b)\nelse c = d");
});
clause("sec-interesting-cases-of-automatic-semicolon-insertion", function () {
    var f = Function("var a = function () { return 1; }\n(function () { return 2; })\nreturn a;");
    same(f(), 1);
});
clause("sec-asi-interesting-cases-in-statement-lists", function () {
    var f = Function("var b = 2, g = 3, x = 4\nvar a = b\n/g/x\nreturn a;");
    same(f(), 2 / 3 / 4);
    same(Function("var t = [1, 2]\nvar v = t\n[0]\nreturn v;")(), 1);
});
clause("sec-asi-cases-with-no-lineterminator-here", function () {
    same(Function("var a = 1, b = 1; a\n++b; return a * 10 + b;")(), 12);
    syntaxError("var a; a\n++");
    same(Function("function* g() { yield\n1; } return g().next().value;")(), undefined);
    same(Function("x: for (;;) { break\nx; } return 1;")(), 1);
});
clause("sec-no-lineterminator-here-automatic-semicolon-insertion-list", function () {
    syntaxError("var a; a\n--"); syntaxError("throw\n1;"); syntaxError("var f = (x)\n=> 1;");
    same(Function("var async = 1; async\nfunction f() {} return typeof f;")(), "function");
});

// 13 Expressions
clause("sec-identifiers-runtime-semantics-evaluation", function () {
    throwsType(ReferenceError, function () { return notDeclaredAnywhere; });
    same(typeof notDeclaredAnywhere, "undefined");
});
clause("sec-this-keyword", function () { same((function () { return this; }).call(globalThis), globalThis); });
clause("sec-this-keyword-runtime-semantics-evaluation", function () {
    var o = { m: function () { return this; } }; same(o.m(), o); same((0, o.m)(), globalThis);
});
clause("sec-identifier-reference", function () {
    syntaxError("'use strict'; var eval;"); syntaxError("'use strict'; arguments = 1;"); syntaxError("var yield; function* g() { yield = 1; }");
    same(Function("var yield = 3; return yield;")(), 3);
});
clause("sec-literals-runtime-semantics-evaluation", function () {
    same(Function("return null")(), null); same(Function("return true")(), true); same(Function("return 'a\\u0062'")(), "ab");
});
clause("sec-array-initializer-runtime-semantics-evaluation", function () {
    var a = [1, , ...[2, 3], ,];
    same(a.length, 5); ok(!(1 in a), "hole"); same(a[3], 3);
    var log = []; [log.push(1), ...[log.push(2)], log.push(3)]; same(log.join(), "1,2,3");
});
clause("sec-function-defining-expressions", function () {
    same((function f() { return typeof f; })(), "function");
    same((class C { static m() { return C.name; } }).m(), "C");
});
clause("sec-static-semantics-template-early-errors", function () {
    syntaxError("`\\unicode`"); syntaxError("`\\01`"); same(Function("return (s => s[0])`\\unicode`")(), undefined);
});
clause("sec-grouping-operator", function () { var x; (x) = 4; same(x, 4); });
clause("sec-grouping-operator-static-semantics-early-errors", function () {
    syntaxError("({a}) = 1;"); syntaxError("([a]) = 1;"); syntaxError("(a, b) = 1;"); parses("(a) = 1; (a.b) = 2;");
});
clause("sec-grouping-operator-runtime-semantics-evaluation", function () {
    var o = { f: function () { return this; } }; same((o.f)(), o); same(delete (o.f), true);
    same((function () { return typeof (undeclaredName); })(), "undefined");
});
clause("sec-optional-chains", function () {
    syntaxError("a?.b`c`"); syntaxError("new a?.b()"); syntaxError("a?.b = 1");
});
clause("sec-optional-chaining-evaluation", function () {
    var o = { a: { b: 1 }, f: function () { return this; } }, n = null, calls = 0;
    same(o?.a.b, 1); same(n?.a.b.c, undefined); same(n?.[calls++], undefined); same(calls, 0);
    same(o.f?.(), o); same(o.g?.(), undefined); same((o?.a).b, 1);
});
clause("sec-void-operator", function () { same(void 0, undefined); });
clause("sec-void-operator-runtime-semantics-evaluation", function () {
    var called = false; same(void (called = true), undefined); same(called, true);
    throwsType(ReferenceError, function () { void notDeclaredAnywhere; });
});
clause("sec-destructuring-assignment-static-semantics-early-errors", function () {
    syntaxError("({ a: 1 } = {});"); syntaxError("[...a, b] = [];"); syntaxError("[...a,] = [];");
    syntaxError("'use strict'; ({ eval } = {});"); parses("({ a: b.c } = {}); [x.y] = [];");
});
clause("sec-comma-operator-runtime-semantics-evaluation", function () {
    var read = 0, o = { get p() { read++; return 1; } };
    same((o.p, 2), 2); same(read, 1);
});

// 14 Statements
clause("sec-expression-statement-runtime-semantics-evaluation", function () {
    same(eval("1; 2;"), 2); same(eval("var o = { get v() { return 5; } }; o.v;"), 5);
});
clause("sec-do-while-statement-static-semantics-early-errors", function () {
    syntaxError("do function f() {} while (0);"); parses("do ; while (0)");
});
clause("sec-while-statement-static-semantics-early-errors", function () { syntaxError("while (0) function f() {}"); });
clause("sec-for-statement-static-semantics-early-errors", function () {
    syntaxError("for (;;) function f() {}"); syntaxError("for (let x;;) { var x; }"); parses("for (let x;;) { let x; break; }");
});
clause("sec-for-in-and-for-of-statements-runtime-semantics-evaluation", function () {
    var keys = []; for (var k in { a: 1, b: 2 }) keys.push(k); same(keys.join(), "a,b");
    var values = []; for (var v of [3, 4]) values.push(v); same(values.join(), "3,4");
    var closed = false, it = { [Symbol.iterator]: function () {
        return { next: function () { return { value: 1, done: false }; }, return: function () { closed = true; return {}; } };
    } };
    for (var x of it) break;
    same(closed, true);
});
clause("sec-continue-statement-static-semantics-early-errors", function () {
    syntaxError("continue;"); syntaxError("x: { continue x; }"); syntaxError("for (;;) { continue missing; }");
});
clause("sec-continue-statement-runtime-semantics-evaluation", function () {
    var n = 0; outer: for (var i = 0; i < 3; i++) { for (;;) { n++; continue outer; } } same(n, 3);
});
clause("sec-break-statement-static-semantics-early-errors", function () { syntaxError("break;"); syntaxError("x: { break y; }"); });
clause("sec-break-statement-runtime-semantics-evaluation", function () {
    var r = 0; block: { r = 1; break block; } same(r, 1); same(eval("do { 2; break; } while (0)"), 2);
});
clause("sec-labelled-statements-runtime-semantics-evaluation", function () {
    same(eval("l: { 3; break l; }"), 3); syntaxError("'use strict'; l: function f() {}");
});
clause("sec-throw-statement-runtime-semantics-evaluation", function () {
    var v = {}; try { throw v; } catch (e) { same(e, v); }
});
clause("sec-debugger-statement-runtime-semantics-evaluation", function () { same(eval("7; debugger;"), 7); });

// 15 Functions
clause("sec-parameter-lists-static-semantics-early-errors", function () {
    syntaxError("'use strict'; function f(a, a) {}"); syntaxError("function f(a, a) { 'use strict'; }");
    syntaxError("(a, a) => 1"); syntaxError("function f(a = super.x) {}"); parses("function f(a, a) {}");
});
clause("sec-async-arrow-function-definitions-static-semantics-early-errors", function () {
    syntaxError("async (a, a) => {}"); syntaxError("async (await) => {}"); syntaxError("async (x = await 1) => {}");
    syntaxError("async await => {}"); parses("async (a, b) => a");
});
clause("sec-static-semantics-asyncconcisebodycontainsusestrict", function () {
    syntaxError("async (a = 1) => { 'use strict'; }"); syntaxError("async ({ a }) => { 'use strict'; }");
    parses("async (a) => { 'use strict'; }");
});

// 16 Scripts
clause("sec-script-semantics-runtime-semantics-evaluation", function () {
    same((0, eval)(""), undefined); same((0, eval)("5"), 5);
});
clause("sec-runtime-semantics-scriptevaluation", function () {
    $262.evalScript("let scriptEvaluationProbe = 1;");
    throwsType(SyntaxError, function () { $262.evalScript("var scriptEvaluationProbe; var scriptEvaluationOther;"); });
    same(typeof scriptEvaluationOther, "undefined", "nothing instantiated after a failed check");
});

// 19 Global object
clause("sec-globalthis", function () { data(globalThis, "globalThis", globalThis, true, false, true); });
[["sec-constructor-properties-of-the-global-object-aggregate-error", "AggregateError"],
 ["sec-constructor-properties-of-the-global-object-bigint64array", "BigInt64Array"],
 ["sec-constructor-properties-of-the-global-object-biguint64array", "BigUint64Array"],
 ["sec-float16array", "Float16Array"], ["sec-float32array", "Float32Array"], ["sec-float64array", "Float64Array"],
 ["sec-int8array", "Int8Array"], ["sec-int16array", "Int16Array"], ["sec-int32array", "Int32Array"], ["sec-set", "Set"],
 ["sec-constructor-properties-of-the-global-object-sharedarraybuffer", "SharedArrayBuffer"],
 ["sec-constructor-properties-of-the-global-object-uint8array", "Uint8Array"], ["sec-uint8clampedarray", "Uint8ClampedArray"],
 ["sec-uint16array", "Uint16Array"], ["sec-uint32array", "Uint32Array"],
 ["sec-constructor-properties-of-the-global-object-weakref", "WeakRef"],
 ["sec-constructor-properties-of-the-global-object-weakset", "WeakSet"]].forEach(function (entry) {
    clause(entry[0], function () {
        data(globalThis, entry[1], undefined, true, false, true);
        same(typeof globalThis[entry[1]], "function"); same(globalThis[entry[1]].name, entry[1]);
    });
});

// 20 Fundamental objects
clause("sec-get-object.prototype.__proto__", function () {
    var getter = Object.getOwnPropertyDescriptor(Object.prototype, "__proto__").get;
    same(getter.call(1), Number.prototype); throwsType(TypeError, function () { getter.call(undefined); });
    same(getter.name, "get __proto__");
});
clause("sec-set-object.prototype.__proto__", function () {
    var setter = Object.getOwnPropertyDescriptor(Object.prototype, "__proto__").set, p = {}, o = {};
    same(setter.call(o, p), undefined); same(Object.getPrototypeOf(o), p);
    same(setter.call(1, p), undefined); same(setter.call(o, 5), undefined); same(Object.getPrototypeOf(o), p);
    throwsType(TypeError, function () { setter.call(Object.preventExtensions({}), p); });
    throwsType(TypeError, function () { setter.call(null, p); });
});
clause("sec-object.prototype.__defineGetter__", function () {
    var o = {}; o.__defineGetter__("x", function () { return 4; });
    var d = Object.getOwnPropertyDescriptor(o, "x"); same(o.x, 4); same(d.enumerable, true); same(d.configurable, true);
    throwsType(TypeError, function () { o.__defineGetter__("y", 1); });
});
clause("sec-object.prototype.__defineSetter__", function () {
    var o = {}, seen; o.__defineSetter__("x", function (v) { seen = v; }); o.x = 3; same(seen, 3);
    throwsType(TypeError, function () { Object.freeze(o).__defineSetter__("z", function () {}); });
});
clause("sec-object.prototype.__lookupGetter__", function () {
    var g = function () {}, o = Object.create({ get a() { return 1; } });
    same(typeof o.__lookupGetter__("a"), "function"); same(o.__lookupGetter__("missing"), undefined);
    Object.defineProperty(o, "b", { get: g }); same(o.__lookupGetter__("b"), g);
    same(Object.create({ a: 1 }).__lookupGetter__("a"), undefined, "data property stops the search");
});
clause("sec-object.prototype.__lookupSetter__", function () {
    var s = function (v) {}, o = {}; Object.defineProperty(o, "c", { set: s }); same(o.__lookupSetter__("c"), s);
    same(Object.create(o).__lookupSetter__("c"), s);
});
clause("sec-properties-of-object-instances", function () { noOwnKeys({}); inherits({}, Object.prototype); });
clause("sec-function.prototype-%symbol.hasinstance%", function () {
    data(Function.prototype, Symbol.hasInstance, undefined, false, false, false);
    var f = Function.prototype[Symbol.hasInstance];
    same(f.name, "[Symbol.hasInstance]"); same(f.length, 1);
    function C() {} same(f.call(C, new C()), true); same(f.call({}, {}), false);
    same(f.call(C.bind(null), new C()), true);
});
clause("sec-function-instances", function () {
    function f(a, b) {} same(f.length, 2); same(f.name, "f"); ok(f.hasOwnProperty("prototype"));
    ok(!(() => 1).hasOwnProperty("prototype"), "arrow"); ok(!({ m() {} }).m.hasOwnProperty("prototype"), "method");
});
clause("sec-function-instances-prototype", function () {
    function f() {} data(f, "prototype", undefined, true, false, false); same(f.prototype.constructor, f);
    data(f.prototype, "constructor", f, true, false, true);
});
clause("sec-boolean.prototype.constructor", function () { data(Boolean.prototype, "constructor", Boolean, true, false, true); });
clause("sec-properties-of-boolean-instances", function () { var b = new Boolean(false); noOwnKeys(b); inherits(b, Boolean.prototype); });
clause("sec-symbol-description", function () {
    same(Symbol("x").description, "x"); same(Symbol().description, undefined); same(Symbol({ toString() { return "y"; } }).description, "y");
    throwsType(TypeError, function () { new Symbol(); });
});
// The host profile adds a non-enumerable own stack property to every error instance, as V8 does.
function errorKeys(e) { return Reflect.ownKeys(e).filter(function (k) { return k !== "stack"; }).join(); }
clause("sec-properties-of-error-instances", function () {
    var e = new Error("m", { cause: 1 });
    data(e, "message", "m", true, false, true); data(e, "cause", 1, true, false, true);
    same(errorKeys(new Error()), ""); inherits(e, Error.prototype);
    same(Object.getOwnPropertyDescriptor(e, "stack").enumerable, false);
});
clause("sec-nativeerror-object-structure", function () {
    [EvalError, RangeError, ReferenceError, SyntaxError, TypeError, URIError].forEach(function (E) {
        inherits(E, Error, E.name); inherits(E.prototype, Error.prototype, E.name);
        data(E, "prototype", E.prototype, false, false, false); same(E.length, 1);
        data(E.prototype, "constructor", E, true, false, true); data(E.prototype, "name", E.name, true, false, true);
        data(E.prototype, "message", "", true, false, true); ok(!E.prototype.hasOwnProperty("toString"), E.name);
        same(E("x") instanceof E, true);
    });
});
clause("sec-properties-of-nativeerror-instances", function () {
    var e = new TypeError("t"); inherits(e, TypeError.prototype); same(errorKeys(e), "message");
});
clause("sec-properties-of-aggregate-error-instances", function () {
    var e = new AggregateError([1], "m"); inherits(e, AggregateError.prototype);
    data(e, "errors", undefined, true, false, true); same(e.errors[0], 1); same(errorKeys(e), "message,errors");
});

// 21 Numbers and dates
clause("sec-properties-of-number-instances", function () { var n = new Number(1); noOwnKeys(n); inherits(n, Number.prototype); });
clause("sec-properties-of-bigint-instances", function () { var n = Object(1n); noOwnKeys(n); inherits(n, BigInt.prototype); });
clause("sec-properties-of-date-instances", function () { var d = new Date(0); noOwnKeys(d); inherits(d, Date.prototype); });

// 22 Text processing
clause("sec-regexp.prototype.constructor", function () { data(RegExp.prototype, "constructor", RegExp, true, false, true); });
clause("sec-regexp-prototype-%symbol.matchall%", function () {
    var f = RegExp.prototype[Symbol.matchAll]; same(f.name, "[Symbol.matchAll]"); same(f.length, 1);
    var re = /a/g; re.lastIndex = 1;
    var it = f.call(re, "aaa"), all = []; for (var m of it) all.push(m.index);
    same(all.join(), "1,2"); same(re.lastIndex, 1, "original lastIndex kept");
    throwsType(TypeError, function () { f.call(1, "a"); });
});
clause("sec-createregexpstringiterator", function () {
    var it = /a/.exec ? "xaxa".matchAll(/a/g) : null;
    same(Object.prototype.toString.call(it), "[object RegExp String Iterator]");
    var single = /a/[Symbol.matchAll]("aa"); same(single.next().value.index, 0); same(single.next().done, true);
    var empty = "ab".matchAll(/(?:)/gu); same([...empty].length, 3);
});
clause("sec-properties-of-regexp-instances", function () { var r = /a/; same(Reflect.ownKeys(r).join(), "lastIndex"); inherits(r, RegExp.prototype); });
clause("sec-lastindex", function () { data(new RegExp("a"), "lastIndex", 0, true, false, false); });

// 23 Indexed collections
clause("sec-get-%typedarray%-%symbol.species%", function () {
    var d = Object.getOwnPropertyDescriptor(TypedArray, Symbol.species);
    same(d.get.call(5), 5); same(d.set, undefined); same(d.get.name, "get [Symbol.species]"); same(d.configurable, true);
});

// 24 Keyed collections
clause("sec-map.prototype.constructor", function () { data(Map.prototype, "constructor", Map, true, false, true); });
clause("sec-properties-of-map-instances", function () { var m = new Map([[1, 2]]); noOwnKeys(m); inherits(m, Map.prototype); });
clause("sec-set.prototype", function () { data(Set, "prototype", Set.prototype, false, false, false); });
clause("sec-set.prototype.constructor", function () { data(Set.prototype, "constructor", Set, true, false, true); });
clause("sec-properties-of-set-instances", function () { var s = new Set([1]); noOwnKeys(s); inherits(s, Set.prototype); });
clause("sec-properties-of-weakset-instances", function () { var s = new WeakSet(); noOwnKeys(s); inherits(s, WeakSet.prototype); });

// 25 Structured data
clause("sec-fixed-length-and-resizable-arraybuffer-objects", function () {
    same(new ArrayBuffer(4).resizable, false); same(new ArrayBuffer(4, { maxByteLength: 8 }).resizable, true);
    throwsType(RangeError, function () { new ArrayBuffer(8, { maxByteLength: 4 }); });
});
clause("sec-arraybuffer.prototype", function () { data(ArrayBuffer, "prototype", ArrayBuffer.prototype, false, false, false); });
clause("sec-properties-of-the-arraybuffer-instances", function () { var b = new ArrayBuffer(1); noOwnKeys(b); inherits(b, ArrayBuffer.prototype); });
clause("sec-sharedarraybuffer-%symbol.species%", function () {
    var d = Object.getOwnPropertyDescriptor(SharedArrayBuffer, Symbol.species); same(d.get.call(3), 3); same(d.set, undefined);
});
clause("sec-properties-of-the-sharedarraybuffer-instances", function () {
    var b = new SharedArrayBuffer(1); noOwnKeys(b); inherits(b, SharedArrayBuffer.prototype);
});
clause("sec-dataview.prototype.constructor", function () { data(DataView.prototype, "constructor", DataView, true, false, true); });
clause("sec-properties-of-dataview-instances", function () {
    var d = new DataView(new ArrayBuffer(1)); noOwnKeys(d); inherits(d, DataView.prototype);
});

// 26 Managing memory
clause("sec-weak-ref.prototype.constructor", function () { data(WeakRef.prototype, "constructor", WeakRef, true, false, true); });
clause("sec-properties-of-weak-ref-instances", function () { var w = new WeakRef({}); noOwnKeys(w); inherits(w, WeakRef.prototype); });
clause("sec-finalization-registry-cleanup-callback", function () {
    throwsType(TypeError, function () { new FinalizationRegistry(1); });
    throwsType(TypeError, function () { FinalizationRegistry(function () {}); });
    same(FinalizationRegistry.length, 1);
});
clause("sec-properties-of-finalization-registry-instances", function () {
    var r = new FinalizationRegistry(function () {}); noOwnKeys(r); inherits(r, FinalizationRegistry.prototype);
});

// 27 Control abstraction
clause("sec-%iteratorhelperprototype%.next", function () {
    var helper = [1, 2].values().map(function (x) { return x * 2; });
    same(helper.next().value, 2); same(helper.next().value, 4); same(helper.next().done, true);
    throwsType(TypeError, function () { IteratorHelperPrototype.next.call({}); });
});
clause("sec-%iteratorhelperprototype%.return", function () {
    var closed = 0, source = { next: function () { return { value: 1, done: false }; }, return: function () { closed++; return {}; } };
    var helper = Iterator.prototype.map.call(source, function (x) { return x; });
    var r = helper.return(); same(r.done, true); same(r.value, undefined); same(closed, 1);
    helper.return(); same(closed, 1, "closed once");
    var concat = Iterator.concat([1], [2]); concat.next(); same(concat.return().done, true);
});
clause("sec-%iteratorhelperprototype%-%symbol.tostringtag%", function () {
    data(IteratorHelperPrototype, Symbol.toStringTag, "Iterator Helper", false, false, true);
});
clause("sec-%wrapforvaliditeratorprototype%.next", function () {
    var calls = 0, it = Iterator.from({ next: function () { calls++; return { value: calls, done: false }; } });
    same(it.next().value, 1); throwsType(TypeError, function () { WrapForValidIteratorPrototype.next.call({}); });
});
clause("sec-%wrapforvaliditeratorprototype%.return", function () {
    var closed = false, it = Iterator.from({ next: function () {}, return: function () { closed = true; return { done: true, value: 7 }; } });
    same(it.return().value, 7); same(closed, true);
    same(Iterator.from({ next: function () {} }).return().done, true, "no return method");
});
clause("sec-get-iterator.prototype.constructor", function () {
    var d = Object.getOwnPropertyDescriptor(Iterator.prototype, "constructor");
    same(d.get.call(undefined), Iterator); same(d.enumerable, false); same(d.configurable, true);
});
clause("sec-set-iterator.prototype.constructor", function () {
    var o = Object.create(Iterator.prototype); o.constructor = 1; same(Object.getOwnPropertyDescriptor(o, "constructor").value, 1);
});
clause("sec-get-iterator.prototype-%symbol.tostringtag%", function () {
    var d = Object.getOwnPropertyDescriptor(Iterator.prototype, Symbol.toStringTag); same(d.get.call(1), "Iterator");
});
clause("sec-set-iterator.prototype-%symbol.tostringtag%", function () {
    var o = Object.create(Iterator.prototype); o[Symbol.toStringTag] = "X"; same(Object.prototype.toString.call(o), "[object X]");
    throwsType(TypeError, function () { Iterator.prototype[Symbol.toStringTag] = "Y"; });
});
clause("sec-promise.prototype.constructor", function () { data(Promise.prototype, "constructor", Promise, true, false, true); });
clause("sec-properties-of-promise-instances", function () { var p = Promise.resolve(); noOwnKeys(p); inherits(p, Promise.prototype); });
clause("sec-generatorfunction-instances", function () {
    var g = GeneratorFunction("a", "yield a"); inherits(g, GeneratorFunction.prototype);
    same(Reflect.ownKeys(g).sort().join(), "length,name,prototype");
});
clause("sec-generatorfunction-instances-length", function () { data(GeneratorFunction("a", "b", ""), "length", 2, false, false, true); });
clause("sec-generatorfunction-instances-name", function () {
    data(GeneratorFunction(""), "name", "anonymous", false, false, true); same((function* named() {}).name, "named");
});
clause("sec-generatorfunction-instances-prototype", function () {
    var g = function* () {}; data(g, "prototype", undefined, true, false, false);
    inherits(g.prototype, GeneratorFunction.prototype.prototype); noOwnKeys(g.prototype);
});
clause("sec-asyncgeneratorfunction-instances", function () {
    var g = AsyncGeneratorFunction(""); inherits(g, AsyncGeneratorFunction.prototype);
    same(Reflect.ownKeys(g).sort().join(), "length,name,prototype");
});
clause("sec-asyncgeneratorfunction-instance-length", function () { data(AsyncGeneratorFunction("a", ""), "length", 1, false, false, true); });
clause("sec-asyncgeneratorfunction-instance-name", function () { data(AsyncGeneratorFunction(""), "name", "anonymous", false, false, true); });
clause("sec-asyncgeneratorfunction-instance-prototype", function () {
    var g = async function* () {}; data(g, "prototype", undefined, true, false, false);
    inherits(g.prototype, AsyncGeneratorFunction.prototype.prototype); noOwnKeys(g.prototype);
});
clause("sec-async-function-prototype-properties-constructor", function () {
    data(AsyncFunction.prototype, "constructor", AsyncFunction, false, false, true);
});

// 28 Reflection
clause("sec-proxy-target-handler", function () {
    throwsType(TypeError, function () { Proxy({}, {}); }); throwsType(TypeError, function () { new Proxy(1, {}); });
    throwsType(TypeError, function () { new Proxy({}, null); });
    var r = Proxy.revocable({}, {}); r.revoke(); same(typeof new Proxy(r.proxy, {}), "object", "revoked target allowed");
});

// ECMA-402
[["sec-intl.displaynames-intro", "DisplayNames"], ["sec-intl.listformat-intro", "ListFormat"], ["sec-intl.locale-intro", "Locale"],
 ["sec-intl.pluralrules-intro", "PluralRules"], ["sec-intl.relativetimeformat-intro", "RelativeTimeFormat"],
 ["sec-intl.segmenter-intro", "Segmenter"]].forEach(function (entry) {
    clause(entry[0], function () { data(Intl, entry[1], undefined, true, false, true); same(Intl[entry[1]].name, entry[1]); });
});
function relevantKeys(Constructor, tag, expected, make) {
    var locale = (make ? make(tag) : new Constructor(tag)).resolvedOptions().locale;
    same(locale, expected, Constructor.name + " " + tag);
    same(Constructor.supportedLocalesOf(["en", "zz-ZZ-u-nu-latn"]).length >= 1, true);
}
clause("sec-intl-collator-internal-slots", function () {
    relevantKeys(Intl.Collator, "en-u-kn-true-nu-arab", "en-u-kn"); same(Intl.Collator.supportedLocalesOf("en").join(), "en");
});
clause("sec-properties-of-intl-collator-instances", function () { var c = new Intl.Collator(); noOwnKeys(c); inherits(c, Intl.Collator.prototype); });
clause("sec-properties-of-intl-datetimeformat-instances", function () {
    var d = new Intl.DateTimeFormat(); noOwnKeys(d); inherits(d, Intl.DateTimeFormat.prototype);
});
clause("sec-Intl.DisplayNames.supportedLocalesOf", function () {
    var f = Intl.DisplayNames.supportedLocalesOf; same(f.length, 1); same(f("en-US").join(), "en-US"); same(f([]).length, 0);
    throwsType(RangeError, function () { f("en", { localeMatcher: "x" }); });
});
clause("sec-Intl.DisplayNames.prototype.constructor", function () {
    data(Intl.DisplayNames.prototype, "constructor", Intl.DisplayNames, true, false, true);
});
clause("sec-properties-of-intl-displaynames-instances", function () {
    var d = new Intl.DisplayNames("en", { type: "region" }); noOwnKeys(d); inherits(d, Intl.DisplayNames.prototype);
});
clause("sec-Intl.DurationFormat-internal-slots", function () { relevantKeys(Intl.DurationFormat, "en-u-nu-arab-co-phonebk", "en-u-nu-arab"); });
clause("sec-Intl.DurationFormat.prototype.constructor", function () {
    data(Intl.DurationFormat.prototype, "constructor", Intl.DurationFormat, true, false, true);
});
clause("sec-Intl.DurationFormat.prototype-%symbol.tostringtag%", function () {
    data(Intl.DurationFormat.prototype, Symbol.toStringTag, "Intl.DurationFormat", false, false, true);
});
clause("sec-properties-of-intl-durationformat-instances", function () {
    var d = new Intl.DurationFormat(); noOwnKeys(d); inherits(d, Intl.DurationFormat.prototype);
});
clause("sec-Intl.ListFormat-internal-slots", function () { relevantKeys(Intl.ListFormat, "en-u-nu-arab", "en"); });
clause("sec-Intl.ListFormat.prototype-toStringTag", function () {
    data(Intl.ListFormat.prototype, Symbol.toStringTag, "Intl.ListFormat", false, false, true);
});
clause("sec-properties-of-intl-listformat-instances", function () { var l = new Intl.ListFormat(); noOwnKeys(l); inherits(l, Intl.ListFormat.prototype); });
clause("sec-intl.locale-internal-slots", function () {
    // "ab" and "cd" are both keys without values, so they sort separately.
    same(new Intl.Locale("en-u-ca-gregory-nu-arab-ab-cd").toString(), "en-u-ab-ca-gregory-cd-nu-arab");
    same(new Intl.Locale("en", { numberingSystem: "thai", hourCycle: "h23" }).toString(), "en-u-hc-h23-nu-thai");
});
clause("sec-properties-of-intl-locale-instances", function () { var l = new Intl.Locale("en"); noOwnKeys(l); inherits(l, Intl.Locale.prototype); });
clause("sec-intl.pluralrules.prototype", function () { data(Intl.PluralRules, "prototype", Intl.PluralRules.prototype, false, false, false); });
clause("sec-intl.pluralrules-internal-slots", function () { relevantKeys(Intl.PluralRules, "en-u-nu-arab", "en"); });
clause("sec-properties-of-intl-pluralrules-instances", function () {
    var p = new Intl.PluralRules(); noOwnKeys(p); inherits(p, Intl.PluralRules.prototype);
});
clause("sec-Intl.RelativeTimeFormat-internal-slots", function () { relevantKeys(Intl.RelativeTimeFormat, "en-u-nu-arab-ca-buddhist", "en-u-nu-arab"); });
clause("sec-Intl.RelativeTimeFormat.prototype-toStringTag", function () {
    data(Intl.RelativeTimeFormat.prototype, Symbol.toStringTag, "Intl.RelativeTimeFormat", false, false, true);
});
clause("sec-properties-of-intl-relativetimeformat-instances", function () {
    var r = new Intl.RelativeTimeFormat(); noOwnKeys(r); inherits(r, Intl.RelativeTimeFormat.prototype);
});
clause("sec-intl.segmenter-internal-slots", function () { relevantKeys(Intl.Segmenter, "en-u-nu-arab", "en"); });
clause("sec-properties-of-intl-segmenter-instances", function () { var s = new Intl.Segmenter(); noOwnKeys(s); inherits(s, Intl.Segmenter.prototype); });
clause("sec-properties-of-segments-instances", function () {
    var segments = new Intl.Segmenter().segment("ab"); noOwnKeys(segments);
    same(typeof segments.containing, "function"); same(segments.containing(1).segment, "b");
});
clause("sec-%intlsegmentiteratorprototype%.next", function () {
    var it = new Intl.Segmenter("en", { granularity: "word" }).segment("hi there")[Symbol.iterator]();
    var first = it.next().value; same(first.segment, "hi"); same(first.index, 0); same(first.isWordLike, true);
    throwsType(TypeError, function () { SegmentIteratorPrototype.next.call({}); });
});
clause("sec-%intlsegmentiteratorprototype%.%symbol.tostringtag%", function () {
    data(SegmentIteratorPrototype, Symbol.toStringTag, "Segmenter String Iterator", false, false, true);
});
clause("sec-properties-of-segment-iterator-instances", function () {
    noOwnKeys(new Intl.Segmenter().segment("a")[Symbol.iterator]());
});
clause("sup-bigint.prototype.tolocalestring", function () {
    same((123456789n).toLocaleString("en-US"), "123,456,789"); same((12n).toLocaleString("de-DE", { style: "currency", currency: "EUR" }), "12,00 €");
    same(BigInt.prototype.toLocaleString.length, 0); throwsType(TypeError, function () { BigInt.prototype.toLocaleString.call(1); });
});

// map_clauses.py runs one check per request, naming it in onlyClause, so each failure is reported in full.
clauseChecks.forEach(function (entry) {
    if (typeof onlyClause === "undefined" || entry[0] === onlyClause) {
        var check = entry[1];
        check();
    }
});
