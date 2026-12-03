using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary><c>ArrayBuffer</c>, the typed arrays and <c>DataView</c>.</summary>
    public class BinaryDataTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // Making them
            ("""{ return new Uint8Array(3); }""", "Uint8Array(3) [0, 0, 0]"),
            ("""{ return new Int16Array([1, 2]); }""", "Int16Array(2) [1, 2]"),
            ("""{ return new Float32Array(new Set([1.5, 2])); }""", "Float32Array(2) [1.5, 2]"),
            ("""{ return new Uint8Array({ length: 2, 0: 7 }); }""", "Uint8Array(2) [7, 0]"),
            ("""{ return new Int32Array(new Int8Array([-1, 2])); }""", "Int32Array(2) [-1, 2]"),
            ("""{ return [Int32Array.of(1, 2), Int32Array.from([1, 2, 3], x => x * x)]; }""", "[Int32Array(2) [1, 2], Int32Array(3) [1, 4, 9]]"),
            ("""{ try { new Uint8Array(-1); } catch (e) { return e.name; } }""", "RangeError"),

            // Conversions on the way in
            ("""{ return new Uint8Array([1, 2, 300, -1]); }""", "Uint8Array(4) [1, 2, 44, 255]"),
            ("""{ return new Int8Array([127, 128, 255, -129]); }""", "Int8Array(4) [127, -128, -1, 127]"),
            ("""{ return new Uint8ClampedArray([300, -5, 1.5, 2.5, NaN]); }""", "Uint8ClampedArray(5) [255, 0, 2, 2, 0]"),
            ("""{ return new Int32Array([2.9, -2.9, "7", NaN, Infinity]); }""", "Int32Array(5) [2, -2, 7, 0, 0]"),
            ("""{ return new Uint32Array([-1]); }""", "Uint32Array(1) [4294967295]"),
            ("""{ return new Float32Array([0.1])[0] == 0.1; }""", "false"),
            ("""{ return new BigInt64Array([1n, -2n, 2n ** 63n]); }""", "BigInt64Array(3) [1n, -2n, -9223372036854775808n]"),
            ("""{ return new BigUint64Array([-1n]); }""", "BigUint64Array(1) [18446744073709551615n]"),
            ("""{ try { new BigInt64Array([1]); } catch (e) { return e.name; } }""", "TypeError"),
            ("""{ try { new Int8Array([1n]); } catch (e) { return e.name; } }""", "TypeError"),

            // Elements and properties
            ("""{ var a = new Int16Array(3); a[0] = 40000; a[5] = 1; a[-1] = 1; return [a[0], a[5], a[-1], a.length]; }""", "[-25536, undefined, undefined, 3]"),
            ("""{ var a = new Float64Array(4); return [a.length, a.byteLength, a.byteOffset, a.BYTES_PER_ELEMENT, Float64Array.BYTES_PER_ELEMENT]; }""", "[4, 32, 0, 8, 8]"),
            ("""{ var a = new Uint8Array([1, 2]); a.extra = 1; return [a.extra, a["1"], 1 in a, 2 in a]; }""", "[undefined, 2, true, false]"),
            ("""{ var a = new Uint8Array([1, 2]); return [typeof a, Array.isArray(a), a instanceof Uint8Array, a instanceof Int8Array, a.constructor === Uint8Array]; }""", "[\"object\", false, true, false, true]"),
            ("""{ return [Object.prototype.toString.call(new Uint8Array(0)), String(new Uint8Array([1, 2])), `${new Int8Array([-1])}`]; }""", "[\"[object Uint8Array]\", \"1,2\", \"-1\"]"),
            ("""{ var a = new Uint8Array([5, 6]); var keys = []; for (var k in a) keys.push(k); return [keys, Object.keys(a), Object.values(a), [...a], Array.from(a)]; }""", "[[\"0\", \"1\"], [\"0\", \"1\"], [5, 6], [5, 6], [5, 6]]"),
            ("""{ return JSON.stringify(new Uint8Array([1, 2])); }""", """{"0":1,"1":2}"""),

            // Methods
            ("""{ var a = new Float64Array([3, 1, NaN, 2, -0, 0]); a.sort(); return [...a].map(x => Object.is(x, -0) ? "-0" : x); }""", "[\"-0\", 0, 1, 2, 3, NaN]"),
            ("""{ return new Int8Array([10, 9, 1]).sort(); }""", "Int8Array(3) [1, 9, 10]"),
            ("""{ return new Int8Array([1, 2, 3]).sort((a, b) => b - a); }""", "Int8Array(3) [3, 2, 1]"),
            ("""{ var a = new Uint8Array([1, 2, 3]); return [a.map(x => x * 100), a.filter(x => x > 1), a.toReversed(), a.toSorted((x, y) => y - x), a.with(0, 9), a]; }""",
                "[Uint8Array(3) [100, 200, 44], Uint8Array(2) [2, 3], Uint8Array(3) [3, 2, 1], Uint8Array(3) [3, 2, 1], Uint8Array(3) [9, 2, 3], Uint8Array(3) [1, 2, 3]]"),
            ("""{ var a = new Uint8Array([1, 2, 3, 4, 5]); return [a.at(-1), a.indexOf(3), a.lastIndexOf(9), a.includes(4), a.join("-"), a.find(x => x > 3), a.findIndex(x => x > 3), a.findLast(x => x < 3), a.findLastIndex(x => x > 9)]; }""",
                "[5, 2, -1, true, \"1-2-3-4-5\", 4, 3, 2, -1]"),
            ("""{ var a = new Float64Array([NaN]); return [a.includes(NaN), a.indexOf(NaN)]; }""", "[true, -1]"),
            ("""{ var a = new Uint8Array([1, 2, 3]); return [a.reduce((x, y) => x + y), a.reduceRight((x, y) => x + "" + y), a.every(x => x > 0), a.some(x => x > 2)]; }""", "[6, \"321\", true, true]"),
            ("""{ var a = new Uint8Array([1, 2, 3]); var seen = []; a.forEach((x, i, arr) => seen.push(arr === a)); return seen; }""", "[true, true, true]"),
            ("""{ var a = new Uint8Array(5); a.fill(7, 1, 3); return a; }""", "Uint8Array(5) [0, 7, 7, 0, 0]"),
            ("""{ var a = new Uint8Array([1, 2, 3, 4, 5]); a.set([9, 9], 3); a.copyWithin(0, 3); return a; }""", "Uint8Array(5) [9, 9, 3, 9, 9]"),
            ("""{ try { new Uint8Array(2).set([1, 2, 3]); } catch (e) { return e.name; } }""", "RangeError"),
            ("""{ var a = new Uint8Array([1, 2, 3]); return [[...a.keys()], [...a.values()], [...a.entries()]]; }""", "[[0, 1, 2], [1, 2, 3], [[0, 1], [1, 2], [2, 3]]]"),
            ("""{ var a = new Uint8Array([1, 2, 3, 4]); var s = a.subarray(1, 3); s[0] = 99; var c = a.slice(1, 3); c[0] = 0; return [a, s, c, s.byteOffset, s.buffer === a.buffer]; }""",
                "[Uint8Array(4) [1, 99, 3, 4], Uint8Array(2) [99, 3], Uint8Array(2) [0, 3], 1, true]"),
            ("""{ var a = new Uint8Array([1, 2, 3, 4]); a.set(a.subarray(0, 2), 1); return a; }""", "Uint8Array(4) [1, 1, 2, 4]"),
            ("""{ try { new Uint8Array(1).map.call([1], x => x); } catch (e) { return e.name; } }""", "TypeError"),

            // ArrayBuffer and shared bytes
            ("""{ var b = new ArrayBuffer(4); var bytes = new Uint8Array(b); var words = new Uint16Array(b); words[0] = 258; return [bytes, b.byteLength]; }""", "[Uint8Array(4) [2, 1, 0, 0], 4]"),
            ("""{ var b = new ArrayBuffer(8); var v = new Int32Array(b, 4, 1); v[0] = -1; return [new Uint8Array(b), v.length, v.byteOffset]; }""", "[Uint8Array(8) [0, 0, 0, 0, 255, 255, 255, 255], 1, 4]"),
            ("""{ try { new Int32Array(new ArrayBuffer(8), 1); } catch (e) { return e.name; } }""", "RangeError"),
            ("""{ try { new Int32Array(new ArrayBuffer(7)); } catch (e) { return e.name; } }""", "RangeError"),
            ("""{ var b = new Uint8Array([1, 2, 3, 4]).buffer.slice(1, -1); return [b.byteLength, new Uint8Array(b)]; }""", "[2, Uint8Array(2) [2, 3]]"),
            ("""{ return [ArrayBuffer.isView(new Uint8Array(1)), ArrayBuffer.isView(new DataView(new ArrayBuffer(1))), ArrayBuffer.isView(new ArrayBuffer(1)), new ArrayBuffer(1) instanceof ArrayBuffer]; }""", "[true, true, false, true]"),
            ("""{ return Object.prototype.toString.call(new ArrayBuffer(1)); }""", "[object ArrayBuffer]"),

            // DataView
            ("""{ var b = new ArrayBuffer(8); var v = new DataView(b); v.setInt32(0, 258); v.setFloat32(4, 1.5, true); return [new Uint8Array(b), v.getInt32(0), v.getFloat32(4, true), v.getUint16(2), v.getUint16(2, true)]; }""",
                "[Uint8Array(8) [0, 0, 1, 2, 0, 0, 192, 63], 258, 1.5, 258, 513]"),
            ("""{ var v = new DataView(new ArrayBuffer(16)); v.setFloat64(0, Math.PI); v.setBigInt64(8, -5n, true); return [v.getFloat64(0) === Math.PI, v.getBigInt64(8, true), v.getBigUint64(8, true) > 0n, v.getInt8(8)]; }""", "[true, -5n, true, -5]"),
            ("""{ var v = new DataView(new ArrayBuffer(4), 1, 2); return [v.byteOffset, v.byteLength, v.buffer.byteLength]; }""", "[1, 2, 4]"),
            ("""{ try { new DataView(new ArrayBuffer(4)).getInt32(1); } catch (e) { return [e.name, e.message]; } }""", "[\"RangeError\", \"Offset is outside the bounds of the DataView\"]"),
            ("""{ try { new DataView([1]); } catch (e) { return e.name; } }""", "TypeError"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}
