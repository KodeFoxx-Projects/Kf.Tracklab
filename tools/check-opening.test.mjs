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
        ['Livery', 2400], ['Helmet', 4600], ['Braking', 5750],
        ['RunwayDive', 6550], ['RunwayPan', 9050], ['CityOrbit', 10500], ['StreetPass', 12770],
        ['Approach', 14020], ['TracksidePass', 17040], ['Kerb', 18220],
        ['Contact', 20620], ['TitleBoom', 23490], ['Menu reveal', 25600]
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
    rows.push([26252, 'stall', 'Frame 157 ms · intro']);
    const result = check(summary);
    assert.equal(result.status, 1);
    assert.match(result.stderr, /Contact at 22\.252 s · 157 ms frame/);
});

test('rejects mismatched, truncated, ambiguous or malformed probe logs', t => {
    const { check, summary } = fixture(t);
    for (const value of [summary.replace('run.jsonl', 'other.jsonl'), summary.split('Live intro')[0],
        summary + '\n' + summary, summary.replace('149.99', 'NaN'), summary.replace('over150=0', '')])
        assert.equal(check(value).status, 1);
});
