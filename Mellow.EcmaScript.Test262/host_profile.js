// Checks the standalone host profile's choices against the constraints ECMA-262 17th edition places on them.
// host_profile.py runs this in the standards runtime, after defining mathCases and mathExpected from V8.
var failures = [];
(function () {
function check(name, ok) { if (!ok) failures.push(name); }
function throwsSyntax(f) { try { f(); return false; } catch (e) { return e instanceof SyntaxError; } }

// 19.2.1 / HostEnsureCanCompileStrings: the profile permits eval and the Function constructor.
    check("compile-strings eval", eval("1 + 1") === 2);
    check("compile-strings Function", Function("a", "return a * 2")(4) === 8);

    // 20.2.3.5 Function.prototype.toString and HostHasSourceTextAvailable: source text is available.
    function sample ( a, b ) { return a /* kept */ + b; }
    check("toString source text", sample.toString() === "function sample ( a, b ) { return a /* kept */ + b; }");
    var native = /^function [\w$]*\(\) \{\s*\[native code\]\s*\}$/;
    check("toString built-in NativeFunction", native.test(Math.max.toString()) && native.test(Function.prototype.toString.call(Array)));
    check("toString bound NativeFunction", /\[native code\]/.test(sample.bind(null).toString()));
    check("toString proxy NativeFunction", /\[native code\]/.test(Function.prototype.toString.call(new Proxy(sample, {}))));
    check("toString getter name", /^function get size\(\) \{\s*\[native code\]\s*\}$/.test(
        Object.getOwnPropertyDescriptor(Map.prototype, "size").get.toString()));

    // 21.3.2.28 Math.random: positive sign, in [0, 1), roughly uniform.
    var sum = 0, low = 0, bad = false;
    for (var i = 0; i < 100000; i++) {
        var r = Math.random();
        if (!(r >= 0 && r < 1) || Object.is(r, -0)) bad = true;
        sum += r; if (r < 0.5) low++;
    }
    check("Math.random range", !bad);
    check("Math.random mean", Math.abs(sum / 100000 - 0.5) < 0.01 && Math.abs(low / 100000 - 0.5) < 0.01);

    // 19.2.5 parseInt: radix 10 keeps every significant digit (the optional zeroing after the 20th is not used).
    check("parseInt 25 digits", parseInt("1234567890123456789012345") === 1234567890123456789012345);
    check("parseInt matches Number", parseInt("9007199254740993000000001") === Number("9007199254740993000000001"));
    // Non-power-of-two radixes are exact for safe integers.
    check("parseInt radix 36", parseInt("zz", 36) === 1295 && parseInt("2gosa7pa2gv", 36) === 9007199254740991);

    // 7.1.4.1.3 RoundMVResult: literals with more than 20 significant digits round correctly.
    check("RoundMVResult", 0.1000000000000000055511151231257827 === 0.1 && 9007199254740993.0000000000001 === 9007199254740994);
    check("RoundMVResult halfway", Number("9007199254740993") === 9007199254740992 && Number("9007199254740993.00000000000000000001") === 9007199254740994);

    // 23.1.3.30.1 SortIndexedProperties: stable, and an inconsistent comparator still yields a permutation.
    var items = []; for (var i = 0; i < 200; i++) items.push({ k: i % 7, i: i });
    items.sort(function (a, b) { return a.k - b.k; });
    var stable = true; for (var i = 1; i < items.length; i++) if (items[i - 1].k === items[i].k && items[i - 1].i > items[i].i) stable = false;
    check("sort stable", stable);
    var mixed = []; for (var i = 0; i < 300; i++) mixed.push(i);
    mixed.sort(function () { return Math.random() - 0.5; });
    check("sort inconsistent permutation", mixed.slice().sort(function (a, b) { return a - b; }).every(function (v, i) { return v === i; }));

    // 14.16 debugger: no debugging facility is enabled, so the statement completes normally.
    check("debugger", eval("1; debugger;") === 1);

    // 11.1.6 ParseText: at least one SyntaxError is reported for several early errors.
    check("early errors", throwsSyntax(function () { eval("let a; let a; break;"); }));

    // 21.4.1.24 SystemTimeZoneIdentifier is an available primary identifier, and the local zone matches it.
    var zone = new Intl.DateTimeFormat().resolvedOptions().timeZone;
    check("system time zone available", typeof zone === "string" && (zone === "UTC" || Intl.supportedValuesOf("timeZone").indexOf(zone) >= 0));

    // 21.4.4.41.3 TimeZoneString: tzName is empty or " (" name ")".
    var text = new Date(0).toString();
    check("TimeZoneString", /^Thu Jan 01 1970 \d\d:\d\d:\d\d GMT[+-]\d{4}( \([^()]+\))?$/.test(text) ||
        /^Wed Dec 31 1969 \d\d:\d\d:\d\d GMT[+-]\d{4}( \([^()]+\))?$/.test(text));

    // 21.4.3.2 Date.parse must accept the strings toString, toUTCString and toISOString produce.
    var d = new Date(2026, 10, 30, 15, 4, 5);
    check("Date.parse round trip", Date.parse(d.toString()) === d.getTime() - d.getMilliseconds() &&
        Date.parse(d.toUTCString()) === d.getTime() - d.getMilliseconds() && Date.parse(d.toISOString()) === d.getTime());

    // Locale-sensitive methods follow ECMA-402, which this profile includes.
    check("toLocaleString via Intl", (1234.5).toLocaleString("en-US") === "1,234.5" &&
        "a".localeCompare("B", "en") < 0 && [1, 2].toLocaleString("en-US") === "1,2");

    // 25.1.3.8 / 25.2.2.4: default resizing and growing; no host-defined limit below maxByteLength.
    var buffer = new ArrayBuffer(8, { maxByteLength: 1 << 20 });
    buffer.resize(1 << 20); check("resize default", buffer.byteLength === 1 << 20);
    var shared = new SharedArrayBuffer(8, { maxByteLength: 64 });
    shared.grow(64); check("grow default", shared.byteLength === 64);

    // HostGetSupportedImportAttributes: only "type" is supported.
    var unsupported = import("./x.js", { with: { other: "x" } });
    unsupported.then(function () { failures.push("unsupported attribute accepted"); }, function (e) {
        if (!(e instanceof TypeError)) failures.push("unsupported attribute error type");
    });

    // B.3.6 IsHTMLDDA: the profile defines no such object.
    check("no HTMLDDA", typeof document === "undefined");

    // 25.1.3.17 SetValueInBuffer: NaN may use any encoding. The runtime writes NaN as 0xFFF8000000000000 and keeps
    // the payload of a NaN read from a buffer.
    var bits = new BigUint64Array([0x7ff8000000000001n]), copy = new Float64Array(1);
    copy[0] = new Float64Array(bits.buffer)[0];
    check("NaN payload kept", new BigUint64Array(copy.buffer)[0] === 0x7ff8000000000001n);
    var view = new DataView(new ArrayBuffer(8)); view.setFloat64(0, NaN);
    check("NaN encoding", view.getBigUint64(0) === 0xfff8000000000000n);

    // 9.7 Agents and 25.4.3.14 DoWait: the main agent can block, and no additional timeout is added.
    var waitStart = Date.now();
    check("main agent can block", Atomics.wait(new Int32Array(new SharedArrayBuffer(8)), 0, 0, 20) === "timed-out" &&
        Date.now() - waitStart < 1000);

    // Reference data: Unicode 17 (Sidetic script), IANA 2026b primary zones, CLDR 48 calendars.
    check("Unicode 17 properties", /^\p{Script=Sidetic}$/u.test("\u{10940}"));
    check("time zones", Intl.supportedValuesOf("timeZone").length === 445);
    check("calendars", Intl.supportedValuesOf("calendar").join() ===
        "buddhist,chinese,dangi,gregory,hebrew,islamic,islamic-civil,islamic-tbla,islamic-umalqura,iso8601,japanese,persian,roc");

    // B.3.6 IsHTMLDDA: the profile defines no such object.
    check("no HTMLDDA", typeof $262.IsHTMLDDA === "undefined");

    // D.3 and D.6: the global object holds the ECMA-262 and ECMA-402 properties plus the host's web timers,
    // queueMicrotask and structuredClone. The Test262 host adds print, $262 and the harness functions.
    var standard = ("globalThis Infinity NaN undefined eval isFinite isNaN parseFloat parseInt decodeURI decodeURIComponent " +
        "encodeURI encodeURIComponent escape unescape AggregateError Array ArrayBuffer Atomics BigInt BigInt64Array " +
        "BigUint64Array Boolean DataView Date Error EvalError FinalizationRegistry Float16Array Float32Array Float64Array " +
        "Function Int8Array Int16Array Int32Array Iterator JSON Map Math Number Object Promise Proxy RangeError " +
        "ReferenceError Reflect RegExp Set SharedArrayBuffer String Symbol SyntaxError TypeError Uint8Array " +
        "Uint8ClampedArray Uint16Array Uint32Array URIError WeakMap WeakRef WeakSet Intl").split(" ");
    var host = "structuredClone setTimeout setInterval clearTimeout clearInterval queueMicrotask".split(" ");
    var harness = ("print $262 assert Test262Error $DONOTEVALUATE $DONE compareArray isNegativeZero isPrimitive " +
        "formatIdentityFreeValue formatSimpleValue __consolePrintHandle__ failures mathCases mathExpected").split(" ");
    var unexpected = Object.getOwnPropertyNames(globalThis).filter(function (n) {
        return standard.indexOf(n) < 0 && host.indexOf(n) < 0 && harness.indexOf(n) < 0;
    });
    check("global extras " + unexpected.join(","), unexpected.length === 0);
    var missing = standard.concat(host).filter(function (n) { return !Object.prototype.hasOwnProperty.call(globalThis, n); });
    check("global missing " + missing.join(","), missing.length === 0);

    // 21.3.2 implementation-approximated Math functions: within 2 ulps of V8 and with the same NaN results.
    var b = new Float64Array(1), u = new BigUint64Array(b.buffer), worst = 0n, far = [];
    for (var i = 0; i < mathCases.length; i++) {
        var c = mathCases[i], got = Math[c[0]](c[1], c[2]), want = BigInt("0x" + mathExpected[i]);
        b[0] = got; var g = u[0]; u[0] = want; var wantNaN = Number.isNaN(b[0]);
        if (wantNaN || Number.isNaN(got)) { if (wantNaN !== Number.isNaN(got)) far.push(c.join()); continue; }
        var d = g > want ? g - want : want - g;
        if (d > 2n) far.push(c.join() + " " + d); else if (d > worst) worst = d;
    }
    check("Math within 2 ulps of V8: " + far.slice(0, 5).join("; "), far.length === 0);
})();

Promise.resolve().then(function () { return Promise.resolve(); }).then(function () {
    if (failures.length) throw new Test262Error("FAILED " + failures.join("; "));
}).then($DONE, $DONE);
