// Concurrency litmus tests for shared memory. Each test runs agents on their own threads and checks that every
// observed outcome is one the memory model permits. atomics_litmus.py runs this file in the standards runtime.
var failures = [];
function check(name, ok, detail) { if (!ok) failures.push(name + (detail ? ": " + detail : "")); }

function reports(count) {
    var all = [];
    while (all.length < count) {
        var r = $262.agent.getReport();
        if (r === null) $262.agent.sleep(1); else all.push(r);
    }
    return all;
}

// Atomic read-modify-write operations never lose an update, and a compare-exchange spin lock protects plain writes.
(function () {
    var AGENTS = 4, ROUNDS = 20000;
    var i32 = new Int32Array(new SharedArrayBuffer(16));
    for (var a = 0; a < AGENTS; a++) {
        $262.agent.start(`$262.agent.receiveBroadcast(function (sab) {
            var i32 = new Int32Array(sab);
            for (var i = 0; i < ${ROUNDS}; i++) {
                Atomics.add(i32, 0, 1);
                while (Atomics.compareExchange(i32, 1, 0, 1) !== 0) ;
                i32[2] = i32[2] + 1;
                Atomics.store(i32, 1, 0);
            }
            $262.agent.report("done"); $262.agent.leaving();
        });`);
    }
    $262.agent.broadcast(i32.buffer);
    reports(AGENTS);
    check("Atomics.add total", Atomics.load(i32, 0) === AGENTS * ROUNDS, String(Atomics.load(i32, 0)));
    check("spin lock total", Atomics.load(i32, 2) === AGENTS * ROUNDS, String(Atomics.load(i32, 2)));
})();

// Message passing: plain writes before an Atomics.store are visible after an Atomics.load that reads it.
(function () {
    var ROUNDS = 300, SIZE = 64;
    var sab = new SharedArrayBuffer(4 * (SIZE + 2));
    var i32 = new Int32Array(sab);
    $262.agent.start(`$262.agent.receiveBroadcast(function (sab) {
        var i32 = new Int32Array(sab);
        for (var round = 1; round <= ${ROUNDS}; round++) {
            for (var i = 2; i < ${SIZE + 2}; i++) i32[i] = round;
            Atomics.store(i32, 0, round);
            Atomics.notify(i32, 0);
            while (Atomics.load(i32, 1) !== round) Atomics.wait(i32, 1, round - 1, 50);
        }
        $262.agent.report("done"); $262.agent.leaving();
    });`);
    $262.agent.broadcast(sab);
    var stale = 0;
    for (var round = 1; round <= ROUNDS; round++) {
        while (Atomics.load(i32, 0) !== round) Atomics.wait(i32, 0, round - 1, 50);
        for (var i = 2; i < SIZE + 2; i++) if (i32[i] !== round) stale++;
        Atomics.store(i32, 1, round);
        Atomics.notify(i32, 1);
    }
    reports(1);
    check("message passing", stale === 0, stale + " stale reads");
})();

// Store buffering: with sequentially consistent atomics, both agents cannot read the other's location as 0.
(function () {
    var ROUNDS = 2000;
    // [0] x, [1] y, [2] round barrier, [3] arrivals, [4] r0 count of (0,0), [5..6] results
    var i32 = new Int32Array(new SharedArrayBuffer(4 * 8));
    for (var a = 0; a < 2; a++) {
        $262.agent.start(`$262.agent.receiveBroadcast(function (sab) {
            var i32 = new Int32Array(sab), me = ${a}, mine = ${a}, other = ${1 - a};
            for (var round = 1; round <= ${ROUNDS}; round++) {
                while (Atomics.load(i32, 2) !== round) ;
                Atomics.store(i32, mine, round);
                var seen = Atomics.load(i32, other);
                Atomics.store(i32, 5 + me, seen === round ? 1 : 0);
                Atomics.add(i32, 3, 1);
            }
            $262.agent.report("done"); $262.agent.leaving();
        });`);
    }
    $262.agent.broadcast(i32.buffer);
    var forbidden = 0, outcomes = {};
    for (var round = 1; round <= ROUNDS; round++) {
        Atomics.store(i32, 3, 0);
        Atomics.store(i32, 2, round);
        while (Atomics.load(i32, 3) !== 2) ;
        var key = Atomics.load(i32, 5) + "" + Atomics.load(i32, 6);
        outcomes[key] = (outcomes[key] || 0) + 1;
        if (key === "00") forbidden++;
    }
    reports(2);
    check("store buffering", forbidden === 0, JSON.stringify(outcomes));
})();

// Tear-free reads: aligned 64-bit element writes are seen whole.
(function () {
    var ROUNDS = 200000;
    var sab = new SharedArrayBuffer(16), big = new BigInt64Array(sab), f64 = new Float64Array(sab);
    $262.agent.start(`$262.agent.receiveBroadcast(function (sab) {
        var big = new BigInt64Array(sab), f64 = new Float64Array(sab), i32 = new Int32Array(sab, 0, 1);
        for (var i = 0; i < ${ROUNDS}; i++) { big[0] = (i & 1) ? -1n : 0n; f64[1] = (i & 1) ? -1.5 : 1e300; }
        $262.agent.report("done"); $262.agent.leaving();
    });`);
    $262.agent.broadcast(sab);
    var torn = 0, reads = 0, done = null;
    while (done === null) {
        for (var i = 0; i < 1000; i++) {
            var b = big[0], f = f64[1];
            if (b !== 0n && b !== -1n) torn++;
            if (f !== 0 && f !== -1.5 && f !== 1e300) torn++;
            reads++;
        }
        done = $262.agent.getReport();
    }
    check("tear-free 64-bit reads", torn === 0, torn + " of " + reads);
})();

// Atomics.notify wakes at most the requested count, in the order the agents began waiting.
(function () {
    var AGENTS = 4;
    var i32 = new Int32Array(new SharedArrayBuffer(16));
    for (var a = 0; a < AGENTS; a++) {
        $262.agent.start(`$262.agent.receiveBroadcast(function (sab) {
            var i32 = new Int32Array(sab);
            while (Atomics.load(i32, 1) !== ${a}) ;
            $262.agent.report("${a} " + Atomics.wait(i32, 0, 0));
            $262.agent.leaving();
        });`);
    }
    // Release the agents one at a time, so they join the waiter list in index order.
    Atomics.store(i32, 1, -1);
    $262.agent.broadcast(i32.buffer);
    for (var a = 0; a < AGENTS; a++) { Atomics.store(i32, 1, a); $262.agent.sleep(100); }
    var first = Atomics.notify(i32, 0, 2);
    var woken = reports(2).sort();
    var rest = Atomics.notify(i32, 0);
    var others = reports(AGENTS - 2).sort();
    check("notify count", first === 2 && rest === AGENTS - 2, first + " then " + rest);
    check("notify order", woken.join() === "0 ok,1 ok" && others.join() === "2 ok,3 ok", woken + " | " + others);
})();

if (failures.length) throw new Test262Error("FAILED " + failures.join("; "));
