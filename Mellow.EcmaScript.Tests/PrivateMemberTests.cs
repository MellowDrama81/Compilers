using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Private fields, methods and accessors (<c>#x</c>), <c>#x in obj</c>, static blocks and <c>new.target</c>.</summary>
    public class PrivateMemberTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // Private fields
            ("{ class C { #x = 1; get() { return this.#x; } } return new C().get(); }", "1"),
            ("{ class C { #x; get() { return this.#x; } } return new C().get(); }", "undefined"),
            ("{ class C { #x = 1; inc() { this.#x++; this.#x += 10; return this.#x; } } return new C().inc(); }", "12"),
            ("{ class C { #x = 1; set(v) { this.#x = v; return this.#x; } } return new C().set(5); }", "5"),
            ("{ class C { #a = 1; #b = this.#a + 1; get() { return [this.#a, this.#b]; } } return new C().get(); }", "[1, 2]"),
            ("{ class C { #x = 1; constructor(v) { this.#x = v; } get x() { return this.#x; } } return new C(3).x; }", "3"),
            ("{ class C { #x = 1; f() { return [1, 2].map(v => v + this.#x); } } return new C().f(); }", "[2, 3]"),
            ("{ class C { #x = 1; f() { var self = this; return function() { return self.#x; }(); } } return new C().f(); }", "1"),
            ("{ class C { #x = 1; static read(o) { return o.#x; } } return C.read(new C()); }", "1"),

            // They're not properties.
            ("{ class C { #x = 1; } var c = new C(); return [Object.keys(c), JSON.stringify(c), c.x, \"#x\" in c]; }", "[[], \"{}\", undefined, false]"),
            ("{ class C { #x = 1; y = 2; } return new C(); }", "C {y: 2}"),
            ("{ class C { #x = 1; } return Reflect.ownKeys(new C()); }", "[]"),
            ("{ class C { #x = 1; } return {...new C()}; }", "{}"),

            // Each class, and each evaluation of a class, has its own names.
            ("{ class A { #x = \"A\"; ax() { return this.#x; } } class B extends A { #x = \"B\"; bx() { return this.#x; } } var b = new B(); return [b.ax(), b.bx()]; }", "[\"A\", \"B\"]"),
            ("{ function make() { return class { #x = 1; static read(o) { return o.#x; } }; } var A = make(), B = make(); try { A.read(new B()); } catch (e) { return e.name; } }", "TypeError"),

            // Private methods and accessors
            ("{ class C { #m() { return 42; } call() { return this.#m(); } } return new C().call(); }", "42"),
            ("{ class C { #m() { return this.v; } v = 3; call() { return this.#m(); } } return new C().call(); }", "3"),
            ("{ class C { #m() { return 1; } same(o) { return this.#m === o.#m; } } return new C().same(new C()); }", "true"),
            ("{ class C { #m() {} t() { try { this.#m = 1; } catch (e) { return e.message; } } } return new C().t(); }", "Private method #m is not writable"),
            ("{ class C { #m() {} name() { return this.#m.name; } } return new C().name(); }", "#m"),
            ("{ class C { get #v() { return 5; } set #v(x) { this.out = x; } t() { this.#v = 9; return [this.#v, this.out]; } } return new C().t(); }", "[5, 9]"),
            ("{ class C { get #v() { return 5; } t() { try { this.#v = 1; } catch (e) { return e.message; } } } return new C().t(); }", "'#v' was defined without a setter"),
            ("{ class C { async #load() { return 7; } run() { return this.#load(); } } var r; new C().run().then(v => r = v); return r; }", "undefined"),
            ("{ class C { *#gen() { yield 1; yield 2; } all() { return [...this.#gen()]; } } return new C().all(); }", "[1, 2]"),
            ("{ class A { hi() { return \"A\"; } } class B extends A { #hi() { return super.hi() + \"B\"; } hi() { return this.#hi(); } } return new B().hi(); }", "AB"),

            // Static private members
            ("{ class C { static #count = 0; static make() { C.#count++; return C.#count; } } C.make(); return C.make(); }", "2"),
            ("{ class C { static #p() { return \"sp\"; } static q() { return this.#p(); } } return C.q(); }", "sp"),
            ("{ class C { static #x = 1; static read(o) { return o.#x; } } try { C.read(new C()); } catch (e) { return e.name; } }", "TypeError"),

            // #x in obj
            ("{ class C { #x = 1; static has(o) { return #x in o; } } return [C.has(new C()), C.has({}), C.has(C)]; }", "[true, false, false]"),
            ("{ class C { #m() {} static has(o) { return #m in o; } } return [C.has(new C()), C.has([])]; }", "[true, false]"),
            ("{ class C { #x; static has(o) { return #x in o; } } try { C.has(1); } catch (e) { return e.name; } }", "TypeError"),
            ("{ class C { #x; static f(o) { return #x in o && o.#x === undefined; } } return C.f(new C()); }", "true"),

            // Optional chaining
            ("{ class C { #x = 1; static f(o) { return o?.#x; } } return [C.f(new C()), C.f(null)]; }", "[1, undefined]"),

            // Errors
            ("{ class C { #x = 1; read(o) { return o.#x; } } try { new C().read({}); } catch (e) { return [e.name, e.message]; } }", "[\"TypeError\", \"Cannot read private member #x from an object whose class did not declare it\"]"),
            ("{ class C { #x = 1; write(o) { o.#x = 1; } } try { new C().write({}); } catch (e) { return e.message; } }", "Cannot write private member #x to an object whose class did not declare it"),
            ("{ class C { m() { return this.#nope; } } return new C().m(); }", "ERROR Private field '#nope' must be declared in an enclosing class"),
            ("{ class C { #x; #x; } }", "ERROR Identifier '#x' has already been declared"),
            ("{ class C { #x; #x() {} } }", "ERROR Identifier '#x' has already been declared"),
            ("{ class C { get #x() { return 1; } static set #x(v) {} } }", "ERROR Identifier '#x' has already been declared"),
            ("{ class C { #constructor() {} } }", "ERROR Classes may not have a private field named '#constructor'"),
            ("{ var o = {#x: 1}; }", "ERROR Private names can only be used in a class"),
            ("{ class Base { constructor(o) { return o; } } class Stamp extends Base { #id = 1; static has(o) { return #id in o; } } var o = {}; new Stamp(o); try { new Stamp(o); } catch (e) { return [Stamp.has(o), e.message]; } }", "[true, \"Cannot initialize #id twice on the same object\"]"),

            // Static blocks
            ("{ class C { static log = []; static { C.log.push(\"block\"); this.log.push(typeof this); } static after = C.log.length; } return [C.log, C.after]; }", "[[\"block\", \"function\"], 2]"),
            ("{ class C { static #secret = 7; static { var v = C.#secret * 2; C.doubled = v; } } return [C.doubled, typeof v]; }", "[14, \"undefined\"]"),
            ("{ var order = []; class C { static a = order.push(\"a\"); static { order.push(\"block\"); } static b = order.push(\"b\"); } return order; }", "[\"a\", \"block\", \"b\"]"),
            ("{ let getX; class C { #x = 5; static { getX = o => o.#x; } } return getX(new C()); }", "5"),
            ("{ class C { static { return 1; } } }", "ERROR Illegal return statement in a class static block"),
            ("{ class C { static {} static {} } return typeof C; }", "function"),

            // new.target
            ("{ function F() { return new.target === F; } return [new F() instanceof F, F()]; }", "[true, false]"),
            ("{ function F() { return typeof new.target; } return F(); }", "undefined"),
            ("{ class A { constructor() { this.t = new.target.name; } } class B extends A {} return [new A().t, new B().t]; }", "[\"A\", \"B\"]"),
            ("{ class A { constructor() { if (new.target === A) throw new TypeError(\"abstract\"); } } class B extends A {} try { new A(); } catch (e) { return [e.message, new B() instanceof B]; } }", "[\"abstract\", true]"),
            ("{ function F() { var g = () => new.target; return g(); } return new F() === F; }", "true"),
            ("{ function F() { this.t = new.target; } var o = Reflect.construct(F, [], Array); return o.t === Array; }", "true"),
            ("{ return typeof new.target; }", "undefined"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}
