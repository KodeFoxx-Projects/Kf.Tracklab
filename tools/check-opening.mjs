// Verify the real-time player clock. Movie Maker uses a fixed frame clock and
// deliberately omits these events. The opening blueprint starts with the music.
import { readFileSync, statSync } from 'node:fs';
import { basename } from 'node:path';

// Keep this independent timing reference in sync with approved soundtrack edits.
const cues = [
    ['Livery', 1940], ['Helmet', 3680], ['Braking', 4400],
    ['Banking', 5180], ['Underpass', 7310], ['Brands', 8210], ['Donington', 9870],
    ['Monster', 11380], ['Jump', 12900], ['Kyalami', 15380], ['PitService', 16920],
    ['Approach', 18920], ['TracksidePass', 21940], ['Kerb', 23120],
    ['Contact', 25520], ['TitleBoom', 28390], ['Menu reveal', 30500]
];
const seconds = ms => (ms / 1000).toFixed(3) + ' s';
const millis = s => Math.round(Number(s) * 1000);
const usage = 'Usage: node tools/check-opening.mjs <tracklab-run.jsonl> [intro-probe.log]';

function lines(file) {
    const stat = statSync(file);
    if (!stat.isFile() || stat.size > 4 * 1024 * 1024) throw Error('Expected a TrackLab log up to 4 MiB.');
    return readFileSync(file, 'utf8').split(/\r?\n/);
}

// The gameplay logger suspends sampling while unfocused. The live intro
// probe measures through those gaps, including native display transitions.
function readProbe(probe, file) {
    const log = lines(probe);
    const runs = log.filter(line => line.startsWith('TRACKLAB_RUN_LOG='));
    // Compare the generated name so a pair can be copied to another machine.
    // Never open a path taken from the contents of a log.
    if (runs.length !== 1 || runs[0].slice('TRACKLAB_RUN_LOG='.length).split(/[\\/]/).at(-1) !== basename(file))
        throw Error('Expected one probe for the supplied JSONL run.');
    const scenario = log.find(line => line.startsWith('INTRO scenario='));
    if (scenario) {
        const mode = /^INTRO scenario=(fullscreen|fixed|resize) /.exec(scenario)?.[1];
        if (!mode) throw Error('Invalid intro scenario.');
        console.log(`Live probe · ${mode}`);
    }
    return log;
}

function checkProbe(log, failures) {
    const summaries = log.filter(line => line.startsWith('INTRO startToSplashMs='));
    if (summaries.length !== 1 || log.indexOf('Live intro probe passed') <= log.indexOf(summaries[0]))
        throw Error('Expected one complete live intro probe.');
    const fields = summaries[0].split(/\s+/);
    function metric(name, integer = false) {
        const values = fields.filter(field => field.startsWith(name + '='));
        const raw = values[0]?.slice(name.length + 1);
        const value = Number(raw);
        if (values.length !== 1 || !/^\d+(?:\.\d+)?$/.test(raw) || !Number.isFinite(value) ||
            (integer && !Number.isSafeInteger(value)))
            throw Error(`Invalid probe metric ${name}.`);
        return value;
    }
    if (metric('frames', true) === 0) throw Error('No live intro frames.');
    const peak = metric('maxMs'), slow = metric('over150', true);
    console.log(`Live probe · peak ${peak} ms · frames ≥150 ms ${slow}`);
    if (log.some(line => line.startsWith('INTRO scenario=resize '))) {
        const maximize = metric('maximizePeakMs'), fullscreen = metric('fullscreenPeakMs');
        console.log(`Resize · maximize ${maximize} ms · fullscreen ${fullscreen} ms`);
        if (Math.max(maximize, fullscreen) >= 150) failures.push('Resize reached the 150 ms frame limit.');
    }
    if (peak >= 150 || slow > 0) failures.push(`Live probe recorded a frame of 150 ms or longer · peak ${peak} ms.`);
}

function check(file, probe) {
    const log = probe === undefined ? undefined : readProbe(probe, file);
    const skips = log?.filter(line => line.startsWith('INTRO skipped')) ?? [];
    let splash, start, previous, index = 0, worst = 0, shot = 'CornerEdit';
    const failures = [];
    for (const [i, line] of lines(file).entries()) {
        if (!line.trim()) continue;
        let row;
        try { row = JSON.parse(line); } catch { throw Error(`Invalid JSON on line ${i+1}.`); }
        if (!Number.isSafeInteger(row?.ms) || typeof row.message !== 'string')
            throw Error(`Invalid run entry on line ${i+1}.`);
        const { kind, message, ms } = row;
        // The last second of the menu fade can still be skipped after reveal.
        if (index === cues.length && ms > previous + 1500) break;
        if (kind === 'intro-skip') {
            const skip = /^source=(Keyboard|Pointer|Gamepad|Mixer|Probe) phase=(boot|warmup|ident|film|handoff)$/.exec(message);
            if (!skip) throw Error('Invalid intro skip record.');
            const [, source, phase] = skip;
            if (log && (skips.length !== 1 || !skips[0].startsWith(`INTRO skipped source=${source} scenario=`) ||
                log.includes('Live intro probe passed')))
                throw Error('Inconsistent intro skip records.');
            console.log(`SKIP · ${source} during ${phase}. Repeat without input to measure timing.`);
            process.exitCode = 3;
            return;
        }
        if (index === cues.length) continue;
        if (kind === 'event' && message === 'KodeFoxx splash') splash = ms;
        if (kind === 'event' && message === 'Intro started') {
            if (splash === undefined || Math.abs(ms - splash - 2400) > 50) failures.push('Missing or mistimed studio splash');
            if (start !== undefined) throw Error('Intro restarted before menu reveal.');
            start = previous = ms;
            continue;
        }
        if (start === undefined) continue;
        if (ms < previous) throw Error(`Run clock reversed on line ${i+1}.`);
        previous = ms;
        const elapsed = ms - start;
        if (kind === 'stall') {
            const duration = Number(/^Frame (\d+) ms\b/.exec(message)?.[1]);
            if (!Number.isFinite(duration)) throw Error(`Unrecognized stall on line ${i+1}.`);
            if (duration >= 150) failures.push(`${shot} at ${seconds(elapsed)} · ${duration} ms frame`);
        }
        // Detailed stall messages can be rate-limited. Use the rolling sample
        // only if even the longest possible 10 s window excludes startup.
        if (kind === 'sample') {
            const peak = Number(/\bmaxFrameMs=(\d+)\b/.exec(message)?.[1]);
            if (peak >= 150 && elapsed >= 10000 + peak)
                failures.push(`Window ending at ${seconds(elapsed)} · peak frame ${peak} ms`);
        }
        if (kind !== 'event' || !/^(Intro |Menu reveal)/.test(message)) continue;
        const match = /^(?:Intro (\w+)|(Menu reveal)) at (\d+\.\d+)s · cue (\d+\.\d+)s$/.exec(message);
        if (!match) throw Error(`Unrecognized intro event on line ${i+1}.`);
        const name = match[1] ?? match[2], [expected, target] = cues[index++];
        if (name !== expected) throw Error(`Expected ${expected} at ${seconds(target)}, got ${name}.`);
        shot = name;
        const at = millis(match[3]), cue = millis(match[4]);
        if (cue !== target) failures.push(`${name} cue changed from ${seconds(target)} to ${seconds(cue)}`);
        // Check the film clock and the actual event time. Allow one 20 Hz frame
        // for delivery and a few ms of timestamp rounding at music start.
        worst = Math.max(worst, Math.abs(at - target), Math.abs(elapsed - target));
        if (at < target || at > target + 50 || elapsed < target - 5 || elapsed > target + 50)
            failures.push(`${name} · expected ${seconds(target)}, film ${seconds(at)}, wall ${seconds(elapsed)}`);
    }
    if (start === undefined) throw Error('Missing “Intro started”. Use --record-intro without --frame-clock.');
    if (index < cues.length) throw Error(`Incomplete opening. Expected ${cues[index][0]} next.`);
    console.log(`CornerEdit → ${cues.map(([name]) => name).join(' → ')}`);
    console.log(`Menu at ${seconds(previous - start)} · largest cue offset ${worst} ms`);
    if (skips.length) throw Error('Missing matching intro skip in the run log.');
    if (log) checkProbe(log, failures);
    else console.log('JSONL only · focus changes can interrupt frame sampling.');
    if (failures.length) throw Error(failures.join('\n'));
    console.log('PASS · All cues on time. No recorded frames of 150 ms or longer during the opening.');
}

if (process.argv.length < 3 || process.argv.length > 4 || process.argv[2] === '--help') {
    console.log(usage);
    process.exitCode = process.argv[2] === '--help' ? 0 : 2;
} else {
    try { check(process.argv[2], process.argv[3]); }
    catch (error) { console.error('Opening check failed\n' + error.message); process.exitCode = 1; }
}
