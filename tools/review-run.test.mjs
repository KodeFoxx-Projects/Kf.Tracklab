import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, utimesSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

const script = fileURLToPath(new URL('./review-run.mjs', import.meta.url));
const event = (ms, kind, message) => JSON.stringify({ utc: '2026-12-15T10:12:34.1234567Z', ms, kind, message });

test('TV review catches sustained slowdown without hitches and counts a short final tow separately', t => {
    const { run, save } = fixture(t);
    const sample = (ms, seconds, fps, max = 42) => event(ms, 'tv-benchmark',
        `t=${seconds} fps=${fps} p95Ms=35 p99Ms=38 maxMs=${max} over50=${max >= 50 ? 1 : 0} cuts=2`);
    const { status, stdout } = run(save('tv.jsonl', [
        sample(10000, 10, 30), sample(20000, 20, 28), sample(30000, 30, 40),
        sample(40000, 40, 35), sample(45000, 45, 20, 153), event(46000, 'session', 'New test'),
        sample(56000, 10, 33), sample(66000, 20, 32), event(76000, 'tv-benchmark', 't=30 fps=NaN'),
        sample(86000, 40, 30), sample(96000, 50, 34), sample(116000, 70, 32)
    ]));
    assert.equal(status, 0);
    assert.match(stdout, /6\/7 ten-second windows below 40 FPS .*longest streak 2/);
    assert.match(stdout, /Lowest TV average  28 FPS ending at 0:20.000 .*p95 35 ms .*p99 38 ms/);
    assert.match(stdout, /20 cuts .*frames ≥50 ms 1 .*longest frame 153 ms\nSkipped 1 incomplete TV/);
});

function fixture(t) {
    const root = mkdtempSync(join(tmpdir(), 'tracklab-review-'));
    t.after(() => rmSync(root, { recursive: true, force: true }));
    const base = process.platform === 'darwin' ? join('Library', 'Application Support') : '';
    const info = readFileSync(new URL('../Editor/BuildInfo.cs', import.meta.url), 'utf8');
    const stampedProfile = info.match(/const string Profile = "([^"]+)";/)?.[1];
    assert.ok(stampedProfile, 'Missing profile in Editor/BuildInfo.cs');
    const profile = join(root, base, stampedProfile);
    const runs = join(profile, 'runs');
    mkdirSync(runs, { recursive: true });
    const run = (...args) => spawnSync(process.execPath, [script, ...args], {
        encoding: 'utf8',
        env: { ...process.env, HOME: root, APPDATA: root, XDG_DATA_HOME: root }
    });
    function save(name, lines, seconds = 100) {
        const path = join(runs, name);
        writeFileSync(path, lines.join('\r\n'));
        utimesSync(path, seconds, seconds);
        return path;
    }
    return { profile, runs, run, save };
}

test('default profile, directory, file and --last select newest JSONL first', t => {
    const { profile, runs, run, save } = fixture(t);
    const old = save('a.jsonl', [event(0, 'startup', 'Earlier build')]);
    save('b.jsonl', [event(0, 'startup', 'Beta 0.1 · macOS'), event(61234, 'exit', 'Clean shutdown')], 200);
    save('irrelevant.txt', [event(0, 'error', 'Ignore this file')], 300);
    for (const args of [[], [profile], [runs]]) {
        const result = run(...args);
        assert.equal(result.status, 0, result.stderr);
        assert.match(result.stdout, /Beta 0.1 · macOS.*1:01\.234.*Clean shutdown/s);
        assert.doesNotMatch(result.stdout, /Earlier build|Ignore this file/);
    }
    assert.match(run('--last', '2', profile).stdout, /b\.jsonl.*a\.jsonl/s);
    assert.match(run(old).stdout, /Earlier build.*interrupted or still running/s);
});

test('reports stints, laps, F8 markers and context while bounding diagnostic spam', t => {
    const { run, save } = fixture(t);
    const path = save('race.jsonl', [
        event(0, 'startup', 'Test build'), event(1, 'session', 'Spa · GT · AI'),
        event(2, 'lap', 'Lap 2 · valid · 1:04.320'), event(3, 'pit', 'Service'),
        event(4, 'marker', 'Lost grip'), event(5, 'camera', 'TV'),
        event(6, 'sample', 'fps=60.0 maxFrameMs=20 framesOver50ms=0 · speed=152'),
        event(7, 'stall', 'Frame 340 ms'),
        event(350, 'sample', 'fps=58.4 maxFrameMs=340 framesOver50ms=1 · speed=155'),
        event(365, 'error', 'Engine issue'),
        ...Array.from({ length: 5000 }, (_, i) => event(i + 366, 'warning', 'Repeated noise')),
        event(6000, 'end', 'Fastest 1:04.320'), event(6010, 'exit', 'Clean shutdown')
    ]);
    const { status, stdout, stderr } = run(path);
    assert.equal(status, 0, stderr);
    assert.match(stdout, /Spa · GT · AI.*Lap 2 · valid.*Service.*Fastest.*Lost grip/s);
    assert.match(stdout, /TV.*speed=152.*Frame 340 ms.*speed=155.*Engine issue/s);
    assert.match(stdout, /Lowest sampled FPS  58.4.*340 ms/);
    assert.equal(stdout.match(/speed=155/g).length, 1);
    assert.match(stdout, /5000 warnings/);
    assert.match(stdout, /Repeated noise +×5000/);
    assert.ok(stdout.length < 2200);
});

test('a later stint and final pit events preserve lap history', t => {
    const { run, save } = fixture(t);
    const path = save('stints.jsonl', [
        event(0, 'design', 'Briarfall Park'), event(1, 'session', 'Formula'),
        event(1000, 'lap', 'Out lap'), event(2000, 'end', 'Finished Formula'),
        event(3000, 'session', 'Truck'), event(4000, 'lap', 'Lap 2 · valid'),
        event(5000, 'pit', 'In lap'), event(6000, 'pit', 'Service'),
        event(7000, 'pit', 'Out lap'), event(8000, 'end', 'Finished Truck'),
        event(9000, 'exit', 'Clean shutdown')
    ]);
    const { stdout } = run(path);
    assert.match(stdout, /2 stints.*2 lap events.*3 pit events/);
    assert.match(stdout, /Briarfall Park.*Formula.*Finished Formula.*Truck.*Lap 2 · valid.*Service.*Finished Truck/s);
});

test('ordinary frame windows accept current and legacy layouts and keep menu samples out of stints', t => {
    const { run, save } = fixture(t);
    const file = save('windows.jsonl', [
        event(0, 'sample', 'fps=51.0 p95Ms=19 p99Ms=28 maxFrameMs=330 framesOver50ms=1 · intro'),
        event(1, 'session', 'Highbank · Formula'),
        event(2, 'sample', 'fps=59.9 p95Ms=17 p99Ms=18 maxFrameMs=22 framesOver50ms=0 · driver=AI'),
        event(3, 'sample', 'fps=58.6 p95Ms=16 p99Ms=21 maxFrameMs=41 framesOver50ms=0 · driver=manual'),
        event(4, 'sample', 'fps=NaN p95Ms=500 maxFrameMs=800'),
        event(5, 'sample', 'fps=0.1 maxFrameMs=999=bad'),
        event(6, 'sample', 'fps=60 p95Ms=NaN p99Ms=500 maxFrameMs=20 · fps=1 maxFrameMs=900'),
        event(7, 'end', 'Garage'),
        event(8, 'sample', 'fps=42.2 maxFrameMs=200 framesOver50ms=1 · menu'),
        event(9, 'session', 'Zolder · GT'),
        event(10, 'sample', 'fps=60 maxFrameMs=20 framesOver50ms=0 · driver=AI'),
        event(11, 'exit', 'Clean shutdown')
    ]);
    const { status, stdout, stderr } = run(file);
    assert.equal(status, 0, stderr);
    const windows = stdout.split('\n').filter(line => line.includes('Lowest sampled FPS'));
    assert.equal(windows.length, 3);
    assert.match(windows[0], /42\.2 .*frame  330 ms .*p95 19 ms .*p99 28 ms/);
    assert.match(windows[1], /58\.6 .*frame  41 ms .*p95 17 ms .*p99 21 ms/);
    assert.match(windows[2], /60 .*frame  20 ms/);
    assert.doesNotMatch(windows[2], /p95|p99/);
});

test('Hard Push keeps private trials apart from live checks, lesson verdicts and rollbacks per stint', t => {
    const { run, save } = fixture(t);
    const brief = (ms, text) => event(ms, 'briefing', text);
    const file = save('lines.jsonl', [
        event(0, 'session', 'Highbank · Formula'),
        brief(1, 'Hard Push · Matched private laps · Formula / Medium / Dry / 55% fuel'),
        brief(2, 'Hard Push · Private AI 28.510 → 28.311 s · 24 tests, 8 linked, 2 invalid'),
        brief(3, 'Hard Push · T2 · Late apex'),
        brief(4, 'Hard Push · 1 turns fitted · Private AI −0.199 s'),
        brief(5, 'Hard Push · Live AI 28.400 s · Private 28.311 s'),
        brief(6, 'Hard Push · Two slower laps · Previous line restored'),
        brief(7, 'L3 · Turn 5 · AI reverted after two slower or invalid attempts'),
        brief(8, 'L4 · Turn 2 · Your line saved · awaiting an AI reference'),
        brief(9, 'L4 · Turn 2 · Your line gained 0.051 s vs simulated AI · test lap 0.044 s faster'),
        brief(10, 'Turn 8 · AI kept its line · No advantage through the turn'),
        brief(11, 'Private AI · 1 of 2 lines adopted on Medium'),
        brief(12, 'Weather · Sunshine · Next Cloudy in 2:00'),
        event(13, 'end', 'Back to garage'),
        event(14, 'session', 'Zolder · GT'),
        brief(15, 'Hard Push · No clean pair · Current line kept'),
        brief(16, 'L2 · Turn 4 · T4–T5 · AI adopted · You gained 0.141 s · AI gained 0.053 s'),
        event(17, 'exit', 'Clean shutdown')
    ]);
    const { status, stdout, stderr } = run(file);
    assert.equal(status, 0, stderr);
    const [formula, gt] = stdout.split('Zolder · GT');
    assert.match(formula, /Highbank · Formula.*private trials.*Private AI 28\.510 → 28\.311.*Live AI 28\.400 s · Private 28\.311/s);
    assert.match(formula, /Corner lessons.*Turn 2 · Your line saved.*test lap 0\.044 s faster.*AI kept its line.*1 of 2 lines adopted/s);
    assert.match(formula, /Line rollbacks.*Two slower laps.*L3 · Turn 5 · AI reverted.*Weather · Sunshine/s);
    assert.match(gt, /No clean pair · Current line kept.*T4–T5 · AI adopted/s);
    assert.doesNotMatch(gt, /28\.311|reverted|restored|Live AI/);
    assert.match(stdout, /2 stints.*0 lap events/);
});

test('briefing floods cannot hide a prior verdict, forge a row or expand retained stint history', t => {
    const { run, save } = fixture(t);
    const file = save('bounded.jsonl', [
        event(0, 'session', 'Oldest stint'), event(1, 'briefing', 'Oldest message'),
        event(2, 'session', 'Second stint'), event(3, 'session', 'Third stint'),
        event(4, 'session', 'Fourth stint'),
        event(5, 'briefing', 'Hard Push · Private AI 60,012 → 59,921 s · 20 tests'),
        event(6, 'briefing', 'Turn 3 · AI reverted after two slower or invalid attempts'),
        event(7, 'briefing', 'Turn 4 · AI adopted · quicker on exit'),
        ...Array.from({ length: 3000 }, (_, i) => event(i + 8, 'briefing', [
            'Hard Push · T' + i + ' · Early apex', 'Turn 1 · AI kept its line', 'Tyre change · Wet'
        ][i % 3])),
        event(4000, 'briefing', 'Weather · \x1b[2J\nforged\u202e'),
        event(4001, 'exit', 'Clean shutdown')
    ]);
    const { status, stdout, stderr } = run(file);
    assert.equal(status, 0, stderr);
    assert.doesNotMatch(stdout, /Oldest|\x1b|\nforged|\u202e/);
    assert.match(stdout, /Second stint.*Fourth stint.*60,012 → 59,921.*AI adopted.*AI reverted/s);
    assert.match(stdout, /Weather · \\u001b/);
    assert.equal(stdout.match(/Early apex/g).length, 2);
    assert.ok(stdout.length < 2100);
});

test('malformed lines, oversized messages and control sequences cannot forge output', t => {
    const { run, save } = fixture(t);
    const path = save('broken.jsonl', [
        '\ufeff' + event(0, 'startup', 'Beta \x1b[2J'), '{', 'null', 'x'.repeat(250000),
        event(10, 'marker', 'text\r\nforged\u202e\u009b1m'), '{"utc":"truncated'
    ]);
    const { status, stdout } = run(path);
    assert.equal(status, 0);
    assert.match(stdout, /Skipped 4/);
    assert.match(stdout, /Beta \\u001b\[2J/);
    assert.match(stdout, /interrupted or still running/);
    assert.doesNotMatch(stdout, /[\x1b\r\u202e\u009b]|\nforged/);
});

test('empty logs, missing logs and invalid counts have useful diagnostics', t => {
    const { run, profile, save } = fixture(t);
    assert.match(run(profile).stderr, /No local playtest logs/);
    assert.match(run(join(profile, 'absent')).stderr, /No local playtest logs/);
    assert.equal(run('--last', '0').status, 2);
    assert.equal(run('--last', '1.5').status, 2);
    assert.match(run(save('empty.jsonl', [])).stdout, /unknown.*interrupted or still running/);
});

test('last three crossings retain provisional status and heat events show recovery', t => {
    const { run, save } = fixture(t);
    const path = save('sectors.jsonl', [
        event(100, 'sector', 'Lap 0 · S1 · 0:18.000 · Partial · driver=AI'),
        event(200, 'sector', 'Lap 1 · S3 · 0:32.000 · Practice · driver=AI'),
        event(300, 'sector', 'Lap 2 · S1 · 0:27.810 · Provisional · driver=AI'),
        event(400, 'sample', 'fps=60 maxFrameMs=20 framesOver50ms=0 · driver=AI tyreC=109 wear=30%'),
        event(500, 'heat', 'Overheating · tyreC=114'),
        event(600, 'driver', 'driver=manual tyreC=118.5 wear=31%'),
        event(700, 'heat', 'Recovered · tyreC=104'),
        event(800, 'sector', 'Lap 2 · S2 · 0:28.006 · Invalid · driver=manual'),
        event(850, 'heat', 'Coolant 133 °C · Engine overheated · Stop and await recovery'),
        event(900, 'exit', 'Clean shutdown')
    ]);
    const { status, stdout, stderr } = run(path);
    assert.equal(status, 0, stderr);
    assert.match(stdout, /4 splits.*Practice.*0:27\.810 · Provisional.*0:28\.006 · Invalid/s);
    assert.doesNotMatch(stdout, /Partial/);
    assert.match(stdout, /118\.5 °C.*0:00\.600.*driver/);
    assert.match(stdout, /Recent heat events.*3 events.*Overheating.*Recovered.*Coolant 133 °C/s);
});

test('tyre peaks use the matching gain channel, time and mute state even when peaks overlap', t => {
    const { run, save } = fixture(t);
    const path = save('tyres.jsonl', [
        event(1000, 'tyres', 'km/h=140 m=480 kerb=0.50 grass=0.00 gravel=0.00 scrub=0.44 mix=0.72/0.00/0.00/0.64 muted=False lap=2 driver=AI'),
        event(2000, 'tyres', 'grass=0.75 gravel=0.25 kerb=0.00 scrub=0.33 mix=0.91/0.87/0.52/0.71 muted=True'),
        event(3000, 'tyres', 'kerb=0.25 grass=0.00 gravel=0.25 scrub=0.00 mix=0.60/0.20/0.66/0.00 muted=False'),
        event(4000, 'exit', 'Clean shutdown')
    ]);
    const { status, stdout, stderr } = run(path);
    assert.equal(status, 0, stderr);
    assert.match(stdout, /normalized mix gains/);
    assert.match(stdout, /0:01\.000 +kerb +0\.50.*gain 0\.72.*Lap 2.*AI.*480 m.*140 km\/h.*unmuted/);
    assert.match(stdout, /0:02\.000 +grass +0\.75.*gain 0\.87.*· +muted/);
    assert.match(stdout, /0:03\.000 +gravel +0\.25.*gain 0\.66/);
    assert.match(stdout, /0:01\.000 +scrub +0\.44.*gain 0\.64/);
    assert.doesNotMatch(stdout, /0\.91|0\.71|0\.52|dB/);
});

test('older runs retain temperature samples without inventing tyre readings', t => {
    const { run, save } = fixture(t);
    const path = save('old.jsonl', [
        event(0, 'startup', 'Older build'),
        event(100, 'sample', 'fps=80.9 maxFrameMs=18 framesOver50ms=0 · driver=AI tyreC=112'),
        event(200, 'driver', 'driver=manual tyreC=90'),
        event(300, 'sample', 'tyreC=NaN'),
        event(400, 'exit', 'Clean shutdown')
    ]);
    const { stdout } = run(path);
    assert.match(stdout, /112 °C.*sample/);
    assert.match(stdout, /No tyre events recorded.*Older builds/);
    assert.doesNotMatch(stdout, /gain 0|sector crossings|heat events/);
});

test('malformed telemetry and zero inputs do not invent contact or expose controls', t => {
    const { run, save } = fixture(t);
    const path = save('bad-mix.jsonl', [
        event(1, 'tyres', 'kerb=0.20 grass=0 gravel=1.2 scrub=NaN mix=3/0/0/0 m=oops muted=\x1b[2J'),
        event(2, 'tyres', 'kerb=0 grass=0 gravel=0 scrub=0 mix=0.5/0.5/0.5/0.5 muted=False'),
        event(3, 'exit', 'Clean shutdown')
    ]);
    const { status, stdout } = run(path);
    assert.equal(status, 0);
    assert.match(stdout, /kerb +0\.20.*gain unavailable/);
    assert.doesNotMatch(stdout, /gravel|grass|scrub|oops|\x1b/);
});

test('separates real incidents and G readings from signal previews', t => {
    const { run, save } = fixture(t);
    const log = save('stint.jsonl', [event(0, 'driver-error', 'offsetM=0.25 peakG=1.30'),
        event(6, 'board', '100 m board struck'), event(7, 'flag-test', 'Blue'),
        event(8, 'impact', 'damage=2 parts=3 peakG=2.53'), event(9, 'flag', 'DoubleYellow'),
        event(10, 'radio', 'Box for repairs.'), event(11, 'sample', 'peakG=0.00'),
        event(12, 'exit', 'Clean shutdown')]);
    const result = run(log);
    assert.equal(result.status, 0, result.stderr);
    assert.match(result.stdout, /2\.53 g.*1 AI correction.*1 board hit.*1 impact/);
    assert.match(result.stdout, /damage=2 parts=3.*100 m board struck.*DoubleYellow.*Box for repairs/s);
    assert.doesNotMatch(result.stdout, /Blue/);
});

test('reports the tow sequence and only the most recent mix', t => {
    const { run, save } = fixture(t);
    const log = save('recovery.jsonl', [event(0, 'audio', 'engine=0.25'),
        event(6, 'impact', 'lost=1 rims=1'), event(7, 'recovery', 'Replay'),
        event(8, 'recovery', 'Back in garage'), event(9, 'audio', 'engine=0.70'),
        event(10, 'exit', 'Clean shutdown')]);
    const result = run(log);
    assert.equal(result.status, 0, result.stderr);
    assert.match(result.stdout, /lost=1 rims=1.*Replay.*Back in garage.*engine=0.70/s);
    assert.doesNotMatch(result.stdout, /engine=0.25/);
});

test('reports graphics results, pace commands and confirmed stunts separately from actual impacts', t => {
    const {save, run} = fixture(t);
    const file = save('run.jsonl', [
        event(0, 'display', 'Fullscreen · 3D scale 0.56 · Balanced'),
        event(1, 'benchmark', 'fps=100.1 p95Ms=11.6 over50=0'),
        event(2, 'pace', 'Push · confidence=52.4%'),
        event(3, 'stunt', 'Force crash confirmed · peakG=1.30'),
        event(4, 'exit', 'Clean shutdown')
    ]);
    const result = run(file);
    assert.equal(result.status, 0);
    for(const text of ['3D scale 0.56', 'p95Ms=11.6', 'Push · confidence=52.4%', 'Force crash confirmed', '0 impacts'])
        assert.ok(result.stdout.includes(text), text);
});

test('summarizes multi-event editor sessions, rejections, undo churn and slow rebuilds', t => {
    const { save, run } = fixture(t);
    const file = save('editor.jsonl', [
        event(0, 'startup', 'Development 0.7 (0.7-20261229.225000) · macOS · Metal'),
        event(1000, 'design', 'Opened SecretCircuit (12 points)'),
        event(2000, 'design', 'Editor mode · Edit->Draw'),
        event(3000, 'design', 'Road edit · point added · point=13/13 elev=0m'),
        event(4500, 'design', 'Editor undo · points=12 closed=True strokes=0 bridges=0'),
        event(5000, 'design', 'Editor redo · points=13 closed=True strokes=0 bridges=0'),
        event(6000, 'design', 'Barrier edit rejected · reason=fewer than 2 points'),
        event(7000, 'design', 'Barrier edit rejected · reason=fewer than 2 points'),
        event(8000, 'design', 'Road edit rejected · chicane · span=3 offset=12m · conflict=Overlap'),
        event(9000, 'design', 'Surface edit · finish=Worn patchSeed=2 dressingSeed=1 overrides=3'),
        event(18000, 'design', 'Editor undo · points=13 closed=True strokes=0 bridges=0'),
        event(19000, 'frame-time', 'editor-rebuild totalMs=24.50 geometryMs=4.10 worldMs=14.20 detailsMs=6.20 points=13'),
        event(20000, 'frame-time', 'editor-rebuild totalMs=41.25 geometryMs=6.00 worldMs=25.00 detailsMs=10.25 points=18'),
        event(21000, 'exit', 'Clean shutdown')
    ]);
    const text = run(file);
    assert.equal(text.status, 0, text.stderr);
    assert.match(text.stdout, /Editor activity  10 events  ·  3 rejected  ·  2 undos  ·  1 redo  ·  1 immediate undo \(≤5 s\)/);
    assert.match(text.stdout, /Top editor rejections  fewer than 2 points \(×2\)  ·  conflict=Overlap \(×1\)/);
    assert.match(text.stdout, /Recent editor actions/);
    assert.match(text.stdout, /Slow editor rebuilds  2 \(≥16 ms\)  ·  worst 41\.25 ms \(geom 6\.00 ms, world 25\.00 ms, details 10\.25 ms, points=18\)/);

    const jsonResult = run('--json', file);
    assert.equal(jsonResult.status, 0, jsonResult.stderr);
    assert.doesNotMatch(jsonResult.stdout, /SecretCircuit/);
    const parsed = JSON.parse(jsonResult.stdout);
    assert.equal(parsed.build, '0.7-20261229.225000');
    assert.equal(parsed.ended, true);
    assert.equal(parsed.counts.design, 10);
    assert.equal(parsed.editor.total, 10);
    assert.equal(parsed.editor.rejected, 3);
    assert.equal(parsed.editor.undos, 2);
    assert.equal(parsed.editor.redos, 1);
    assert.equal(parsed.editor.undoChurn, 1);
    assert.equal(parsed.editor.categories['Circuit opened'], 1);
    assert.equal(parsed.editor.categories['Surface edit'], 1);
    assert.deepEqual(parsed.editor.topRejections, [
        { reason: 'fewer than 2 points', count: 2 },
        { reason: 'conflict=Overlap', count: 1 }
    ]);
    assert.deepEqual(parsed.editor.slowRebuilds, {
        count: 2,
        worstTotalMs: 41.25,
        worstGeometryMs: 6,
        worstWorldMs: 25,
        worstDetailsMs: 10.25,
        worstPoints: 18
    });
});

test('--json with --last returns a redacted array of runs', t => {
    const { profile, save, run } = fixture(t);
    save('SecretFile.jsonl', [
        event(0, 'startup', 'Dev (0.7-20261229.100000)'),
        event(10, 'design', 'Opened Rejected reason=SecretOne'),
        event(20, 'exit', 'Clean')
    ], 100);
    save('second.jsonl', [
        event(0, 'startup', 'Dev (0.7-20261229.110000)'),
        event(10, 'design', 'Saved SecretTwo'),
        event(11, 'design', 'Road edit rejected · reason=SecretReason'),
        event(12, 'design', 'Bridge rejected · conflict=SecretConflict'),
        event(20, 'exit', 'Clean')
    ], 200);
    const result = run('--json', '--last', '2', profile);
    assert.equal(result.status, 0, result.stderr);
    assert.doesNotMatch(result.stdout, /Secret|\.jsonl/);
    const runs = JSON.parse(result.stdout);
    assert.equal(runs.length, 2);
    assert.equal(runs[0].build, '0.7-20261229.110000');
    assert.equal(runs[1].build, '0.7-20261229.100000');
    assert.equal(runs[1].editor.rejected, 0);
    assert.deepEqual(runs[0].editor.topRejections, [
        { reason: 'Bridge rejected', count: 1 }, { reason: 'Road rejected', count: 1 }
    ]);
});
