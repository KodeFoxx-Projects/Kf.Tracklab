import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

const script = fileURLToPath(new URL('./check-opening.mjs', import.meta.url));

function fixture(t) {
    const root = mkdtempSync(join(tmpdir(), 'tracklab-opening-'));
    t.after(() => rmSync(root, { recursive: true, force: true }));
    const run = join(root, 'run.jsonl'), probe = join(root, 'intro.log');
    const rows = [
        [100, 'stall', 'Frame 492 ms'], [1600, 'event', 'KodeFoxx splash'], [4000, 'event', 'Intro started'],
        [19659, 'sample', 'fps=73.8 maxFrameMs=118 framesOver50ms=1']
    ];
    for (const [name, ms] of [
        ['Livery', 1940], ['Helmet', 3680], ['Braking', 4400],
        ['Banking', 5180], ['Underpass', 7310], ['Brands', 8210], ['Donington', 9870],
        ['Monster', 11380], ['Jump', 12900], ['Kyalami', 15380], ['PitService', 16920],
        ['Approach', 18920], ['TracksidePass', 21940], ['Kerb', 23120],
        ['Contact', 25520], ['TitleBoom', 28390], ['Menu reveal', 30500]
    ]) {
        const time = (ms / 1000).toFixed(3);
        rows.push([4000 + ms, 'event', `${name === 'Menu reveal' ? '' : 'Intro '}${name} at ${time}s · cue ${time}s`]);
    }
    const summary = [
        'TRACKLAB_RUN_LOG=C:\\unavailable\\copied profile\\run.jsonl',
        'INTRO startToSplashMs=1021.9 splashMs=2403.6 frames=1492 maxMs=149.99 over150=0',
        'Live intro probe passed'
    ].join('\r\n');
    function check(log) {
        writeFileSync(run, rows.sort(([a], [b]) => a - b)
            .map(([ms, kind, message]) => JSON.stringify({ ms, kind, message })).join('\n'));
        if (log !== undefined) writeFileSync(probe, log);
        return spawnSync(process.execPath, [script, run, ...(log === undefined ? [] : [probe])], { encoding: 'utf8' });
    }
    return { rows, summary, check };
}

test('preserves JSONL-only timing and accepts a relocated pair without opening the embedded path', t => {
    const { check, summary } = fixture(t);
    assert.equal(check().status, 0);
    const pair = check(summary);
    assert.equal(pair.status, 0, pair.stderr);
    assert.match(pair.stdout, /peak 149\.99 ms/);
});

test('probe catches a full-screen hitch across a focus gap despite the engine pass marker', t => {
    const { check, summary } = fixture(t);
    for (const metrics of ['maxMs=156.83 over150=1', 'maxMs=150.00 over150=0', 'maxMs=149.99 over150=1']) {
        const result = check(summary.replace('maxMs=149.99 over150=0', metrics));
        assert.equal(result.status, 1);
        assert.match(result.stderr, /Live probe recorded/);
    }
});

test('a clean probe cannot override a JSONL stall during the film', t => {
    const { check, rows, summary } = fixture(t);
    rows.push([31152, 'stall', 'Frame 157 ms · intro']);
    const result = check(summary);
    assert.equal(result.status, 1);
    assert.match(result.stderr, /Contact at 27\.152 s · 157 ms frame/);
});

test('rejects mismatched, truncated, ambiguous or malformed probe logs', t => {
    const { check, summary } = fixture(t);
    for (const value of [summary.replace('run.jsonl', 'other.jsonl'), summary.split('Live intro')[0],
        summary + '\n' + summary, summary.replace('149.99', 'NaN'), summary.replace('over150=0', '')])
        assert.equal(check(value).status, 1);
});

test('skips before the first frame and during the final fade remain unscored', t => {
    for (const [ms, source, phase] of [[50, 'Gamepad', 'boot'], [1200, 'Pointer', 'warmup'],
        [2000, 'Keyboard', 'ident'], [5000, 'Mixer', 'film'], [35100, 'Keyboard', 'handoff']]) {
        const { check, rows, summary } = fixture(t);
        const log = summary.split('\r\n')[0] + `\nINTRO scenario=fullscreen initialMode=Fullscreen\nINTRO skipped source=${source} scenario=fullscreen`;
        rows.push([ms, 'intro-skip', `source=${source} phase=${phase}`]);
        for (const result of [check(), check(log)]) {
            assert.equal(result.status, 3, result.stderr);
            assert.match(result.stdout, /SKIP/);
            assert.doesNotMatch(result.stdout, /PASS/);
        }
        assert.equal(check(summary).status, 1);
        assert.equal(check(log.replace('run.jsonl', 'other.jsonl')).status, 1);
    }
});

test('a malformed source never echoes typed content', t => {
    const { check, rows } = fixture(t);
    rows.push([5000, 'intro-skip', 'source=Keyboard phase=film private text']);
    const result = check();
    assert.equal(result.status, 1);
    assert.doesNotMatch(result.stdout + result.stderr, /private text/);
});

test('resize peaks use the same 150 ms gate as uninterrupted fullscreen playback', t => {
    const { check, summary } = fixture(t);
    const log = 'INTRO scenario=resize initialMode=Windowed\n' +
        summary.replace('over150=0', 'over150=0 maximizePeakMs=149.99 fullscreenPeakMs=21.1');
    assert.equal(check(log).status, 0);
    for (const metric of ['maximizePeakMs=149.99', 'fullscreenPeakMs=21.1']) {
        const result = check(log.replace(metric, metric.split('=')[0] + '=150.0'));
        assert.equal(result.status, 1);
        assert.match(result.stderr, /Resize reached/);
    }
});
