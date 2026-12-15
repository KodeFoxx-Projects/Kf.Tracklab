import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, utimesSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

const script = fileURLToPath(new URL('./review-run.mjs', import.meta.url));
const event = (ms, kind, message) => JSON.stringify({ utc: '2026-12-15T10:12:34.1234567Z', ms, kind, message });

function fixture(t) {
    const root = mkdtempSync(join(tmpdir(), 'tracklab-review-'));
    t.after(() => rmSync(root, { recursive: true, force: true }));
    const base = process.platform === 'win32' ? 'Godot' : process.platform === 'darwin'
        ? join('Library', 'Application Support', 'Godot') : 'godot';
    const profile = join(root, base, 'app_userdata', 'Kf.TrackLab');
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
        event(0, 'design', 'Ardenne Park'), event(1, 'session', 'Formula'),
        event(1000, 'lap', 'Out lap'), event(2000, 'end', 'Finished Formula'),
        event(3000, 'session', 'Truck'), event(4000, 'lap', 'Lap 2 · valid'),
        event(5000, 'pit', 'In lap'), event(6000, 'pit', 'Service'),
        event(7000, 'pit', 'Out lap'), event(8000, 'end', 'Finished Truck'),
        event(9000, 'exit', 'Clean shutdown')
    ]);
    const { stdout } = run(path);
    assert.match(stdout, /2 stints.*2 lap events.*3 pit events/);
    assert.match(stdout, /Ardenne Park.*Formula.*Finished Formula.*Truck.*Lap 2 · valid.*Service.*Finished Truck/s);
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
