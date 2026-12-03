using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// <c>new</c> with constructor functions and built-ins, classes (constructors, methods, getters and setters, static
    /// members, fields, <c>extends</c> and <c>super</c>), and <c>instanceof</c>.
    /// </summary>
    public class ClassTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // new with a constructor function
            ("{ function Point(x, y) { this.x = x; this.y = y; } return new Point(1, 2); }", "Point {x: 1, y: 2}"),
            ("{ function Point(x) { this.x = x; } Point.prototype.double = function() { return this.x * 2; }; return new Point(4).double(); }", "8"),
            ("{ function F() { this.a = 1; } var f = new F; return f.a; }", "1"),
            ("{ function F() { this.a = 1; return {b: 2}; } return new F(); }", "{b: 2}"),
            ("{ function F() { this.a = 1; return 5; } return new F(); }", "F {a: 1}"),
            ("{ function F() {} return new F() instanceof F; }", "true"),
            ("{ function F() {} function G() {} return new F() instanceof G; }", "false"),
            ("{ function F() {} return F.prototype.constructor === F; }", "true"),
            ("{ function F() {} return new F().constructor === F; }", "true"),
            ("{ function F() {} return Object.keys(new F()); }", "[]"),
            ("{ var lib = {Thing: function(n) { this.n = n; }}; return new lib.Thing(3).n; }", "3"),
            ("{ var lib = {Thing: function(n) { this.n = n; }}; return new lib[\"Thing\"](3).n; }", "3"),
            ("{ var make = function() { return function(n) { this.n = n; }; }; return new (make())(7).n; }", "7"),
            ("{ function F() { this.v = 1; } return new F().v + 1; }", "2"),
            ("{ function F() { this.arguments = arguments; } return new F(1, 2).arguments; }", "[1, 2]"),
            ("{ function F(...items) { this.items = items; } return new F(...[1, 2]).items; }", "[1, 2]"),
            ("{ var o = {}; return new o(); }", "ERROR o is not a constructor"),
            ("{ var n = 1; return new n; }", "ERROR n is not a constructor"),
            ("{ var o = {m() {}}; return new o.m(); }", "ERROR m is not a constructor"),
            ("{ function F() {} F.count = 3; return F.count; }", "3"),
            ("{ function F() {} return F.name; }", "F"),

            // new with built-ins, which also work without it
            ("{ var m = new Map(); m.set(1, 2); return m; }", "Map(1) {1 => 2}"),
            ("{ return new Set([1, 1, 2]).size; }", "2"),
            ("{ return new RegExp(\"a+\", \"g\"); }", "/a+/g"),
            ("{ return new Date(0).getTime(); }", "0"),
            ("{ return new Error(\"bad\").message; }", "bad"),
            ("{ return new TypeError(\"bad\"); }", "TypeError: bad"),

            // Classes
            ("{ class Point { constructor(x, y) { this.x = x; this.y = y; } } return new Point(1, 2); }", "Point {x: 1, y: 2}"),
            ("{ class Point { constructor(x, y) { this.x = x; this.y = y; } sum() { return this.x + this.y; } } return new Point(1, 2).sum(); }", "3"),
            ("{ class Empty {} return new Empty(); }", "Empty {}"),
            ("{ class A { m() { return 1; } } return typeof A; }", "function"),
            ("{ class A { m() { return 1; } } return A.name; }", "A"),
            ("{ class A { m() { return 1; } } return Object.keys(new A()); }", "[]"),
            ("{ class A { m() { return 1; } } var r = []; for (var k in new A()) r.push(k); return r; }", "[]"),
            ("{ class A { m() {} } return A.prototype.m.name; }", "m"),
            ("{ class A {} return A(); }", "ERROR Class constructor A cannot be invoked without 'new'"),
            ("{ class A { m() {} } return new (new A().m)(); }", "ERROR m is not a constructor"),
            ("{ class A { constructor() { return {other: true}; } } return new A(); }", "{other: true}"),
            ("{ class A { constructor() { return 1; } } return new A(); }", "A {}"),
            ("{ class A { constructor() {} constructor() {} } return 1; }", "ERROR A class may only have one constructor"),
            ("{ class A { ;; m() { return 2; }; } return new A().m(); }", "2"),
            ("{ class A { \"quoted name\"() { return 1; } 2() { return 2; } } var a = new A(); return [a[\"quoted name\"](), a[2]()]; }", "[1, 2]"),
            ("{ var key = \"dyn\"; class A { [key + \"amic\"]() { return 3; } } return new A().dynamic(); }", "3"),
            ("{ class A { static() { return 1; } get() { return 2; } set() { return 3; } } var a = new A(); return [a.static(), a.get(), a.set()]; }", "[1, 2, 3]"),
            ("{ class A { delete() { return 1; } } return new A().delete(); }", "1"),

            // A class is block-scoped, has a temporal dead zone, and can refer to itself by name.
            ("{ { class A {} } return typeof A; }", "undefined"),
            ("{ new A(); class A {} }", "ERROR Cannot access 'A' before initialization"),
            ("{ class A { make() { return new A(); } } var B = A; A = null; return new B().make() instanceof B; }", "true"),
            ("{ class A {} class A {} }", "ERROR A already declared"),
            ("{ class A { static self() { A = 1; } } A.self(); }", "ERROR Assignment to constant variable 'A'"),

            // Class expressions
            ("{ const Point = class { constructor(x) { this.x = x; } }; return new Point(1); }", "Point {x: 1}"),
            ("{ const Point = class {}; return Point.name; }", "Point"),
            ("{ return new (class { m() { return 4; } })().m(); }", "4"),
            ("{ var make = base => class extends base { two() { return 2; } }; class A { one() { return 1; } } var C = make(A); var c = new C(); return c.one() + c.two(); }", "3"),

            // Fields
            ("{ class A { x = 1; y; } return new A(); }", "A {x: 1, y: undefined}"),
            ("{ class A { x = 1; y = this.x + 1; } return new A(); }", "A {x: 1, y: 2}"),
            ("{ class A { x = 1; constructor() { this.y = this.x * 10; } } return new A(); }", "A {x: 1, y: 10}"),
            ("{ var n = 0; class A { id = ++n; } new A(); return new A().id; }", "2"),
            ("{ class A { list = []; } var a = new A(), b = new A(); a.list.push(1); return b.list; }", "[]"),
            ("{ class A { n = 5; get = () => this.n; } var f = new A().get; return f(); }", "5"),
            ("{ var k = \"computed\"; class A { [k] = 1; } return new A(); }", "A {computed: 1}"),
            ("{ class A { \"a b\" = 1; } return new A()[\"a b\"]; }", "1"),

            // Getters and setters
            ("{ class Temp { constructor(c) { this.c = c; } get f() { return this.c * 9 / 5 + 32; } set f(v) { this.c = (v - 32) * 5 / 9; } } var t = new Temp(100); t.f = 32; return [t.c, t.f]; }", "[0, 32]"),
            ("{ class A { get x() { return 1; } } var a = new A(); return [a.x, Object.keys(a)]; }", "[1, []]"),
            ("{ class A { get x() { return 1; } } var a = new A(); a.x = 2; }", "ERROR Cannot set property x, which has only a getter"),
            ("{ class A { set x(v) { this.y = v; } } var a = new A(); a.x = 3; return [a.y, a.x]; }", "[3, undefined]"),
            ("{ class A { static get answer() { return 42; } } return A.answer; }", "42"),
            ("{ class A { get [\"comp\" + \"uted\"]() { return 1; } } return new A().computed; }", "1"),
            ("{ class A { get x() { return 1; } } class B extends A { get x() { return super.x + 1; } } return new B().x; }", "2"),
            ("{ class A { set x(v) { this.log = \"A\" + v; } } class B extends A {} var b = new B(); b.x = 1; return b.log; }", "A1"),
            ("{ class A { get x() { return this.v; } } var a = new A(); a.v = 9; return a.x; }", "9"),

            // Static members
            ("{ class A { static create() { return new A(); } } return A.create() instanceof A; }", "true"),
            ("{ class A { static count = 2; static double = A.count * 2; } return [A.count, A.double]; }", "[2, 4]"),
            ("{ class A { static who() { return this.name; } } class B extends A {} return [A.who(), B.who()]; }", "[\"A\", \"B\"]"),
            ("{ class A { static base() { return \"A\"; } } class B extends A { static base() { return super.base() + \"B\"; } } return B.base(); }", "AB"),
            ("{ class A { static x = 1; } class B extends A {} return B.x; }", "1"),
            ("{ class A { static m() {} } return typeof new A().m; }", "undefined"),
            ("{ class A { static x = 1; static y = this.x + 1; } return A.y; }", "2"),
            ("{ class A { static x = 1; } return Object.keys(A); }", "[\"x\"]"),

            // extends and super
            ("{ class Animal { constructor(name) { this.name = name; } speak() { return this.name + \" makes a sound\"; } } class Dog extends Animal { speak() { return this.name + \" barks\"; } } return new Dog(\"Rex\").speak(); }", "Rex barks"),
            ("{ class A { constructor(x) { this.x = x; } } class B extends A {} return new B(5); }", "B {x: 5}"),
            ("{ class A { constructor(x) { this.x = x; } } class B extends A { constructor(x, y) { super(x); this.y = y; } } return new B(1, 2); }", "B {x: 1, y: 2}"),
            ("{ class A { hi() { return \"A\"; } } class B extends A { hi() { return super.hi() + \"B\"; } } class C extends B { hi() { return super.hi() + \"C\"; } } return new C().hi(); }", "ABC"),
            ("{ class A { who() { return this.tag; } } class B extends A { constructor() { super(); this.tag = \"b\"; } who() { return \"via \" + super.who(); } } return new B().who(); }", "via b"),
            ("{ class A { m() { return 1; } } class B extends A { m() { return super[\"m\"]() + 1; } } return new B().m(); }", "2"),
            ("{ class A {} class B extends A { m() { return super.missing; } } return new B().m(); }", "undefined"),
            ("{ class A { constructor() { this.order = [\"A\"]; } } class B extends A { f = this.order.push(\"field\"); constructor() { super(); this.order.push(\"B\"); } } return new B().order; }", "[\"A\", \"field\", \"B\"]"),
            ("{ class A { constructor() { this.kind = new.target.name; } } return new A().kind; }", "A"),
            ("{ class A {} class B extends A { constructor() { this.x = 1; super(); } } new B(); }", "ERROR Must call super constructor in derived class before accessing 'this'"),
            ("{ class A {} class B extends A { constructor() {} } new B(); }", "ERROR Must call super constructor in derived class before accessing 'this' or returning from derived constructor"),
            ("{ class A {} class B extends A { constructor() { return {own: 1}; } } return new B(); }", "{own: 1}"),
            ("{ class A {} class B extends A { constructor() { super(); super(); } } new B(); }", "ERROR Super constructor may only be called once"),
            ("{ class A { constructor() { super(); } } new A(); }", "ERROR 'super' keyword unexpected here"),
            ("{ function f() { return super.x; } f(); }", "ERROR 'super' keyword unexpected here"),
            ("{ class B extends 5 {} }", "ERROR Class extends value 5 is not a constructor"),
            ("{ class B extends (() => 1) {} }", "ERROR Class extends value () => { ... } is not a constructor"),
            ("{ function Base(n) { this.n = n; } Base.prototype.get = function() { return this.n; }; class Sub extends Base { constructor() { super(4); } } return new Sub().get(); }", "4"),
            ("{ class A { constructor(a, b) { this.s = a + b; } } class B extends A { constructor(...xs) { super(...xs); } } return new B(1, 2).s; }", "3"),

            // Extending Error
            ("{ class NotFound extends Error { constructor(what) { super(what + \" not found\"); this.name = \"NotFound\"; } } try { throw new NotFound(\"file\"); } catch (e) { return [e.name, e.message, e instanceof NotFound, e instanceof Error, e instanceof TypeError]; } }", "[\"NotFound\", \"file not found\", true, true, false]"),
            ("{ class Oops extends TypeError { get code() { return 42; } } var e = new Oops(\"x\"); return [String(e), e.code, e instanceof TypeError, e instanceof Error]; }", "[\"TypeError: x\", 42, true, true]"),
            ("{ class E extends Error { describe() { return \"E: \" + this.message; } } return new E(\"m\").describe(); }", "E: m"),
            ("{ class E extends Map {} }", "ERROR Class extends value function Map() { [native code] } is not a constructor"),

            // instanceof
            ("{ class A {} class B extends A {} var b = new B(); return [b instanceof B, b instanceof A]; }", "[true, true]"),
            ("{ class A {} class B extends A {} return [new A() instanceof B, B instanceof A]; }", "[false, false]"),
            ("{ class A {} return [1 instanceof A, null instanceof A, {} instanceof A]; }", "[false, false, false]"),
            ("{ return [Map() instanceof Map, Set() instanceof Set, Map() instanceof Set, /a/ instanceof RegExp, Date(0) instanceof Date]; }", "[true, true, false, true, true]"),
            ("{ return [Error(\"x\") instanceof Error, TypeError(\"x\") instanceof Error, Error(\"x\") instanceof TypeError, RangeError(\"x\") instanceof RangeError]; }", "[true, true, false, true]"),
            ("{ return [[] instanceof Math.max, \"s\" instanceof String]; }", "[false, false]"),
            ("{ return 1 instanceof 2; }", "ERROR Right-hand side of 'instanceof' is not callable: 2"),
            ("{ return {} instanceof {}; }", "ERROR Right-hand side of 'instanceof' is not callable: {}"),
            ("{ function F() {} var o = Object.create(F.prototype); return o instanceof F; }", "true"),
            ("{ class A {} return Object.getPrototypeOf(new A()) === A.prototype; }", "true"),
            ("{ return [Object.getPrototypeOf({}) === Object.prototype, Object.getPrototypeOf(Object.create(null))]; }", "[true, null]"),
            ("{ return [1 instanceof Object, {} instanceof Object, [] instanceof Object, Object.create(null) instanceof Object]; }", "[false, true, true, false]"),
            ("{ class A {} var a = new A(); return a instanceof A && !(a instanceof Map) ? \"ok\" : \"no\"; }", "ok"),

            // The examples in the README
            ("{ class Shape { sides = 0; static count = 0; constructor(name) { this.name = name; Shape.count++; } describe() { return this.name + \" with \" + this.sides + \" sides\"; } get isPolygon() { return this.sides >= 3; } static create(name) { return new Shape(name); } } " +
             "class Square extends Shape { sides = 4; constructor(size) { super(\"square\"); this.size = size; } get area() { return this.size ** 2; } describe() { return super.describe() + \", area \" + this.area; } } " +
             "var s = new Square(3); Shape.create(\"blob\"); return [s.describe(), s instanceof Shape, s.isPolygon, Shape.count, s]; }",
             "[\"square with 4 sides, area 9\", true, true, 2, Square {sides: 4, name: \"square\", size: 3}]"),
            ("{ var temperature = { celsius: 20, get fahrenheit() { return this.celsius * 9 / 5 + 32; }, set fahrenheit(f) { this.celsius = (f - 32) * 5 / 9; }, }; temperature.fahrenheit = 212; return temperature.celsius; }", "100"),
            ("{ class ValidationError extends Error { constructor(field) { super(field + \" is invalid\"); this.name = \"ValidationError\"; this.field = field; } } try { throw new ValidationError(\"email\"); } catch (e) { if (e instanceof ValidationError) return [e.field, String(e)]; else throw e; } }", "[\"email\", \"ValidationError: email is invalid\"]"),
            ("{ var double = x => x * 2; var add = (a, b) => a + b; var greet = ({name}, greeting = \"Hi\") => { return greeting + \", \" + name; }; var make = () => ({ id: 1 }); return [double(2), add(1, 2), greet({name: \"Ann\"}), [3, 1, 2].sort((a, b) => a - b), make()]; }", "[4, 3, \"Hi, Ann\", [1, 2, 3], {id: 1}]"),

            // Methods see this, and super only through the object they were defined on.
            ("{ class A { m() { return this; } } var m = new A().m; return m(); }", "undefined"),
            ("{ class Counter { n = 0; inc() { this.n++; return this; } } return new Counter().inc().inc().n; }", "2"),
            ("{ class A { toString() { return \"an A\"; } } return \"\" + new A(); }", "an A"),
            ("{ class A { toString() { return \"an A\"; } } return `${new A()}!`; }", "an A!"),
            ("{ var o = {toString() { return \"custom\"; }}; return \"\" + o; }", "custom"),
            ("{ class E extends Error { toString() { return \"E!\"; } } return \"\" + new E(\"m\"); }", "E!"),

            // new binds as in JavaScript: its argument list is its own, and a following call or member applies to the result.
            ("{ class A { constructor() { this.v = 1; } get() { return this.v; } } return new A().get(); }", "1"),
            ("{ var ns = {A: class { constructor() { this.v = 2; } }}; return new ns.A().v; }", "2"),
            ("{ var ns = {inner: {A: class { constructor() { this.v = 3; } }}}; return new ns.inner.A; }", "A {v: 3}"),
            ("{ class A { constructor() { this.v = 4; } } return (new A).v; }", "4"),
            ("{ class A { constructor(n) { this.n = n; } } return [new A(1), new A(2)].map(a => a.n); }", "[1, 2]"),
            ("{ function f() { return 1; } return typeof new f(); }", "object"),
            ("{ class A {} new A.x(); }", "ERROR A.x is not a constructor"),
            ("{ function f() { return function() { return 5; }; } return new f()(); }", "5"),

            // How functions and classes print
            ("{ function add(a, b = 1) { return a + b; } return add; }", "function add(a, b = 1) { ... }"),
            ("{ return [x => x, () => 1]; }", "[(x) => { ... }, () => { ... }]"),
            ("{ class A {} return A; }", "class A { ... }"),
        };

        private static readonly string[] invalid =
        {
            "class A extends {}",
            "class A { x = 1 }",
            "class A { static static m() {} }",
            "class A { get x(a) {} }",
            "class A { set x() {} }",
            "class A { m() }",
            "var new = 1;",
            "var class = 1;",
            "new;",
            "super;",
            "class A { a: 1 }",
        };

        public static IEnumerable<object[]> Programs => Cases(programs);
        public static IEnumerable<object[]> Invalid => invalid.Select(source => new object[] { source });

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));

        [Theory]
        [MemberData(nameof(Invalid))]
        public void DoesNotParse(string source) => Assert.Equal("ERROR Not complete", Run("{ " + source + " }"));
    }
}
