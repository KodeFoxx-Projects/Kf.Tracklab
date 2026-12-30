// Local, read-only summaries of Storage/RunLog.cs output. No game or SDK required.
import { createReadStream, readdirSync, readFileSync, statSync } from 'node:fs';
import { homedir } from 'node:os';
import { basename, join } from 'node:path';

const usage = 'Usage: node tools/review-run.mjs [--last N] [--json] [profile-directory | runs-directory | run.jsonl]';
const env = process.env;
const root = process.platform === 'win32' ? env.APPDATA || join(homedir(), 'AppData', 'Roaming')
    : process.platform === 'darwin' ? join(homedir(), 'Library', 'Application Support')
    : env.XDG_DATA_HOME || join(homedir(), '.local', 'share');
const project = readFileSync(new URL('../project.godot', import.meta.url), 'utf8');
const profile = project.match(/^config\/custom_user_dir_name="(TrackLab-\d+(?:\.\d+){1,3}\/(?:Release|Preview))"$/m)?.[1];
if (!profile) throw new Error('Missing versioned TrackLab profile in project.godot');
const defaultRuns = join(root, profile, 'runs');

function safe(text, limit = 220) {
    // Include ANSI escapes, C1 controls, bidi overrides and Unicode line breaks.
    const value = text.slice(0, limit).replace(/[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]/gu,
        c => '\\u' + c.codePointAt(0).toString(16).padStart(4, '0'));
    return value + (text.length > limit ? '…' : '');
}

function newest(path, count) {
    const info = statSync(path, { throwIfNoEntry: false });
    if (!info) return [];
    if (info.isFile()) return [path];
    if (!info.isDirectory()) throw new Error('Expected a regular file or directory.');
    const runs = join(path, 'runs');
    const directory = statSync(runs, { throwIfNoEntry: false })?.isDirectory() ? runs : path;
    return readdirSync(directory, { withFileTypes: true })
        .filter(entry => entry.isFile() && /\.jsonl$/i.test(entry.name))
        .map(entry => join(directory, entry.name))
        .map(file => ({ file, time: statSync(file, { throwIfNoEntry: false })?.mtimeMs }))
        .filter(entry => entry.time !== undefined)
        .sort((a, b) => b.time - a.time || b.file.localeCompare(a.file))
        .slice(0, count).map(entry => entry.file);
}

// Bound both the input snapshot (the game may still be running) and partial lines.
async function* lines(file) {
    const size = statSync(file).size;
    if (!size) return;
    let tail = '';
    for await (const chunk of createReadStream(file, { encoding: 'utf8', end: size - 1 })) {
        const parts = (tail + chunk).split('\n');
        tail = parts.pop().slice(0, 16385);
        for (const part of parts) yield part;
    }
    if (tail) yield tail;
}

function parse(line) {
    if (line.length > 16384) return;
    try {
        const { utc, ms, kind, message } = JSON.parse(line);
        if (typeof utc !== 'string' || !Number.isFinite(Date.parse(utc)) ||
            !Number.isSafeInteger(ms) || ms < 0 || typeof kind !== 'string' ||
            !/^[a-z][a-z-]{0,47}$/.test(kind) || typeof message !== 'string') return;
        return { utc, ms, kind, message };
    } catch { /* A crash or concurrent append may leave an incomplete line. */ }
}

function time(ms) {
    const minutes = Math.floor(ms / 60000);
    return minutes + ':' + ((ms % 60000) / 1000).toFixed(3).padStart(6, '0');
}

const row = e => time(e.ms).padStart(10) + '  ' + e.kind.padEnd(8) + ' ' + safe(e.message, e.kind === 'error' ? 512 : 260);
function keep(list, item, max) {
    list.push(item);
    if (list.length > max) list.shift();
}

// ObserveTyres writes the four TyreGains channels in this order.
const channels = ['kerb', 'grass', 'gravel', 'scrub'];
function reading(value, max = Infinity) {
    if (!/^(?:\d+(?:\.\d+)?|\.\d+)$/.test(value)) return;
    const number = Number(value);
    if (Number.isFinite(number) && number <= max) return number;
}

function tyrePeaks(peaks, event) {
    const fields = new Map(event.message.split(/\s+/).map(item => item.split('=')));
    const gains = fields.get('mix')?.split('/') ?? [];
    const muted = fields.get('muted')?.toLowerCase();
    const speed = reading(fields.get('km/h')), distance = reading(fields.get('m'));
    const lap = reading(fields.get('lap')), driver = fields.get('driver');
    const details = [Number.isSafeInteger(lap) ? 'Lap ' + lap : '', ['AI', 'manual'].includes(driver) ? driver : '',
        distance === undefined ? '' : distance + ' m', speed === undefined ? '' : speed + ' km/h',
        muted === 'true' ? 'muted' : muted === 'false' ? 'unmuted' : ''].filter(Boolean);
    for (const [i, channel] of channels.entries()) {
        const input = reading(fields.get(channel), 1);
        if (input === undefined || input === 0 || input < (peaks.get(channel)?.input ?? 0)) continue;
        // Pair each peak with its own mix setting. A later release tail is a different observation.
        const gain = gains.length === channels.length ? reading(gains[i], 1) : undefined;
        peaks.set(channel, { input, gain, ms: event.ms, details });
    }
}

// A steadily slow shot may never produce a single 50 ms frame. Track complete
// ten-second windows, keeping the final partial window for hitch counts only.
function observeTV(tv, event) {
    const fields = new Map(event.message.split(/\s+/).map(item => item.split('=')));
    const [elapsed, fps, p95, p99, max, slow, cuts] =
        ['t', 'fps', 'p95Ms', 'p99Ms', 'maxMs', 'over50', 'cuts'].map(key => reading(fields.get(key)));
    if (![elapsed, fps, p95, p99, max].every(Number.isFinite) || !Number.isSafeInteger(slow) ||
        !Number.isSafeInteger(cuts) || !elapsed || !fps) {
        tv.previous = tv.streak = 0;
        tv.invalid++;
        return;
    }
    if (elapsed <= tv.previous) tv.previous = tv.streak = 0;
    const span = elapsed - tv.previous;
    tv.previous = elapsed;
    tv.cuts += cuts;
    tv.slow += slow;
    tv.max = Math.max(tv.max, max);
    if (span < 9.95 || span > 10.5) {
        tv.streak = 0;
        return;
    }
    tv.windows++;
    tv.p95 = Math.max(tv.p95, p95);
    tv.p99 = Math.max(tv.p99, p99);
    if (!tv.lowest || fps < tv.lowest.fps) tv.lowest = { fps, ms: event.ms };
    if (fps < 40) {
        tv.below++;
        tv.longest = Math.max(tv.longest, ++tv.streak);
    } else tv.streak = 0;
}

// Current windows add percentile fields between FPS and the maximum. Older
// builds have no percentiles. Ignore anything after the driving context starts.
function observeSample(stats, message) {
    const fields = new Map(message.split(' · ', 1)[0].split(/\s+/).map(item => item.split('='))
        .filter(pair => pair.length === 2));
    const fps = reading(fields.get('fps'), Number.MAX_SAFE_INTEGER);
    const max = reading(fields.get('maxFrameMs'));
    if (!fps || !Number.isSafeInteger(max)) return;
    stats.low = Math.min(stats.low ?? Infinity, fps);
    stats.longest = Math.max(stats.longest ?? 0, max);
    for (const key of ['p95Ms', 'p99Ms']) {
        const value = reading(fields.get(key), max);
        if (value !== undefined) stats[key] = Math.max(stats[key] ?? 0, value);
    }
}

function sampleSummary(stats) {
    const parts = ['Lowest sampled FPS  ' + stats.low, 'longest sampled frame  ' + stats.longest + ' ms'];
    if (stats.p95Ms !== undefined) parts.push('worst window p95 ' + stats.p95Ms + ' ms');
    if (stats.p99Ms !== undefined) parts.push('worst window p99 ' + stats.p99Ms + ' ms');
    return parts.join('  ·  ');
}

// Sum consecutive phases within one event only. A pit launch already includes
// the session, and its request interval includes staged voice reads.
const loadPhases = new Map([
    ['startup', ['setup', 'circuit', 'launch']],
    ['session', ['setup', 'surface', 'records', 'telemetry', 'scene', 'voices', 'audio', 'control']],
    ['pit-load', ['requestToLaunch', 'launch']]
]);
function observeLoad(loads, message) {
    const [kind, ...parts] = message.split(/\s+/);
    const phases = loadPhases.get(kind);
    if (!phases) return;
    const fields = new Map(parts.map(part => part.split('=')));
    const times = phases.map(phase => reading(fields.get(phase + 'Ms'), Number.MAX_SAFE_INTEGER));
    if (times.includes(undefined)) return;
    const total = times.reduce((a, b) => a + b, 0);
    const peak = Math.max(...times);
    const label = `${total.toFixed(2)} ms (${phases[times.indexOf(peak)]} ${peak.toFixed(2)} ms)`;
    const prior = loads.get(kind);
    if (!prior) loads.set(kind, { first: label, later: 0 });
    else {
        prior.later++;
        if (!prior.slowest || total > prior.slowest.total) prior.slowest = { total, label };
    }
}

function newStint(start) {
    return { start, laps: [], events: [], samples: {}, notes: [], trials: [], turns: [], live: [],
        decisions: [], saved: [], gains: [], kept: [], summaries: [], rollbacks: [], reverted: [] };
}

// Keep independent limits. One private search can list dozens of turn changes,
// and routine engineering notes must never evict a rollback or a live check.
function briefing(s, e) {
    const text = e.message;
    if (text.startsWith('Hard Push · ')) {
        const detail = text.slice('Hard Push · '.length);
        if (detail.startsWith('Live AI ')) keep(s.live, e, 2);
        else if (/^(Matched private laps|Private AI )/.test(detail)) keep(s.trials, e, 3);
        else if (/^T\d+ · /.test(detail)) keep(s.turns, e, 2);
        else if (/Previous line restored|Reverting/.test(detail)) keep(s.rollbacks, e, 2);
        else keep(s.decisions, e, 2);
    } else if (text.includes('AI reverted')) keep(s.reverted, e, 2);
    else if (/^(Private AI · |AI recalled |AI tested )/.test(text)) keep(s.summaries, e, 2);
    else if (/^(L\d+ · )?Turn \d+ · /.test(text)) {
        if (/AI kept its line|Simulated AI was/.test(text)) keep(s.kept, e, 2);
        else if (/AI adopted|AI will try it|test lap .* faster/.test(text)) keep(s.gains, e, 2);
        else if (/saved|awaiting/i.test(text)) keep(s.saved, e, 2);
        else keep(s.notes, e, 3);
    } else keep(s.notes, e, 3);
}

const byTime = (a, b) => a.ms - b.ms;
function stintRows(s) {
    const lines = [s.start, ...s.laps, ...s.events].filter(Boolean).sort(byTime).map(row);
    if (!s.start) lines.unshift('  No matching session header');
    if (s.samples.low !== undefined) lines.push('  ' + sampleSummary(s.samples));
    const section = (title, events) => {
        if (events.length) lines.push('  ' + title, ...events.sort(byTime).map(row));
    };
    section('Hard Push · private trials, live checks and decisions',
        [...s.trials, ...s.turns, ...s.live, ...s.decisions]);
    section('Corner lessons and private test results', [...s.saved, ...s.gains, ...s.kept, ...s.summaries]);
    section('Line rollbacks', [...s.rollbacks, ...s.reverted]);
    section('Other engineering notes', s.notes);
    return lines;
}

function observeRebuild(rebuilds, e) {
    if (!e.message.startsWith('editor-rebuild ')) return;
    const fields = new Map(e.message.slice('editor-rebuild '.length).split(/\s+/).map(part => part.split('=')));
    const totalMs = reading(fields.get('totalMs'), Number.MAX_SAFE_INTEGER);
    const geometryMs = reading(fields.get('geometryMs'), Number.MAX_SAFE_INTEGER);
    const worldMs = reading(fields.get('worldMs'), Number.MAX_SAFE_INTEGER);
    const detailsMs = reading(fields.get('detailsMs'), Number.MAX_SAFE_INTEGER);
    const points = reading(fields.get('points'), Number.MAX_SAFE_INTEGER);
    if ([totalMs, geometryMs, worldMs, detailsMs].includes(undefined) || !Number.isSafeInteger(points)) return;
    rebuilds.count++;
    const item = { totalMs, geometryMs, worldMs, detailsMs, points, ms: e.ms };
    if (!rebuilds.worst || totalMs > rebuilds.worst.totalMs) rebuilds.worst = item;
    keep(rebuilds.recent, item, 5);
}

function designCategory(message) {
    if (message.startsWith('Editor undo')) return 'Undo';
    if (message.startsWith('Editor redo')) return 'Redo';
    if (message.startsWith('Road edit rejected')) return 'Road rejected';
    if (message.startsWith('Road edit cancelled')) return 'Road cancelled';
    if (message.startsWith('Road edit') || message.startsWith('Inserted chicane')) return 'Road edit';
    if (message.startsWith('Bridge rejected') || message.startsWith('Flyover bridge rejected')) return 'Bridge rejected';
    if (message.startsWith('Bridge ') || message.startsWith('Flyover bridge ')) return 'Bridge built';
    if (message.startsWith('Barrier edit rejected')) return 'Barrier rejected';
    if (message.startsWith('Barrier edit')) return 'Barrier edit';
    if (message.startsWith('Surface edit rejected')) return 'Surface rejected';
    if (message.startsWith('Surface edit')) return 'Surface edit';
    if (message.startsWith('Kerb paint')) return 'Kerb paint';
    if (message.startsWith('Terrain edit rejected') || message.startsWith('Terrain code rejected')) return 'Terrain rejected';
    if (message.startsWith('Terrain ')) return 'Terrain edit';
    if (message.startsWith('Water edit rejected')) return 'Water rejected';
    if (message.startsWith('Water edit')) return 'Water edit';
    if (message.startsWith('Scenery edit rejected')) return 'Scenery rejected';
    if (message.startsWith('Scenery edit')) return 'Scenery edit';
    if (message.startsWith('Map reference rejected')) return 'Map rejected';
    if (message.startsWith('Map reference')) return 'Map reference';
    if (message.startsWith('Crew edit rejected')) return 'Crew rejected';
    if (message.startsWith('Crew edit')) return 'Crew edit';
    if (message.startsWith('Driver edit rejected')) return 'Driver rejected';
    if (message.startsWith('Driver edit')) return 'Driver edit';
    if (message.startsWith('Garage paint')) return 'Garage paint';
    if (message.startsWith('Toggle ') || message.startsWith('Set pit side') || message.startsWith('Reset ')) return 'Circuit setting';
    if (message.startsWith('Circuit saved') || message.startsWith('Saved ')) return 'Circuit saved';
    if (message.startsWith('Opened ') || message.startsWith('Copied ')) return 'Circuit opened';
    if (message.startsWith('Editor mode')) return 'Mode switch';
    if (message.startsWith('Editor view rejected')) return 'View rejected';
    if (message.startsWith('Editor view')) return 'View switch';
    if (message.startsWith('Dialog opened')) return 'Dialog opened';
    if (message.startsWith('Dialog cancelled')) return 'Dialog cancelled';
    return 'Editor state';
}

// A design event can include free-form names. Only known diagnostics can be
// shared verbatim, even when a message contains a reason= or conflict= field.
const publicReasons = new Set([
    'fewer than 2 points', 'fewer than 3 points', 'insufficient offset', '256-point limit reached',
    'less than 6 m from existing point', 'select a straight on a closed circuit', 'circuit not closed',
    'stroke limit reached', 'point is on water', 'invalid terrain bounds', 'object limit reached',
    'river limit reached', 'keep at least two points', 'points too close', 'scale out of range', 'save failed'
]);
const publicConflicts = new Set(['Overlap', 'FoldedCorner', 'PitLane', 'ShortPit', 'WaterSpan', 'PitBank']);
function rejectionReason(message, category) {
    const reason = message.match(/\breason=([^·]+)/)?.[1]?.trim();
    if (publicReasons.has(reason)) return reason;
    const conflict = message.match(/\bconflict=([^\s·]+)/)?.[1]?.trim();
    if (publicConflicts.has(conflict)) return 'conflict=' + conflict;
    return category;
}

function isUndoChurnTarget(message) {
    return !/^(?:Editor (?:undo|redo|mode|view)|Dialog (?:opened|cancelled)|Opened |Saved |Circuit saved)/.test(message);
}

function observeDesign(editor, e) {
    editor.total++;
    const category = designCategory(e.message);
    editor.categories.set(category, (editor.categories.get(category) || 0) + 1);
    keep(editor.recent, e, 8);
    if (category.endsWith(' rejected')) {
        editor.rejected++;
        const reason = rejectionReason(e.message, category);
        editor.rejectionReasons.set(reason, (editor.rejectionReasons.get(reason) || 0) + 1);
        return;
    }
    if (e.message.startsWith('Editor undo')) {
        editor.undos++;
        while (editor.editTimes.length) {
            const at = editor.editTimes.pop();
            if (e.ms >= at && e.ms - at <= 5000) {
                editor.undoChurn++;
                break;
            }
        }
    } else if (e.message.startsWith('Editor redo')) {
        editor.redos++;
    } else if (isUndoChurnTarget(e.message)) {
        keep(editor.editTimes, e.ms, 64);
    }
}

async function analyze(file) {
    const counts = Object.create(null);
    const stints = [], markers = [], recent = [];
    const sectors = [], heat = [], peaks = new Map(), control = [], impacts = [], recovery = [], audio = [];
    const display = [], pace = [], benchmarks = [];
    const tv = { previous: 0, streak: 0, longest: 0, below: 0, windows: 0, invalid: 0,
        p95: 0, p99: 0, max: 0, slow: 0, cuts: 0 };
    const editor = { total: 0, rejected: 0, undos: 0, redos: 0, undoChurn: 0,
        editTimes: [], categories: new Map(), rejectionReasons: new Map(), recent: [] };
    const rebuilds = { count: 0, worst: null, recent: [] };
    let peakG;
    let hottest;
    const issues = new Map([['error', []], ['warning', []], ['stall', []]]);
    let first, startup, last, sample, action, skipped = 0, brokenTail = false;
    const samples = {};
    const loads = new Map();
    let stint;
    for await (const line of lines(file)) {
        const raw = line.trim();
        if (!raw) continue;
        const e = parse(raw);
        brokenTail = !e;
        if (!e) { skipped++; tv.previous = tv.streak = 0; continue; }
        first ??= e;
        last = e;
        const kind = ['exception', 'fatal', 'crash'].includes(e.kind) ? 'error' : e.kind;
        counts[kind] = (counts[kind] || 0) + 1;
        if (kind === 'startup') startup ??= e;
        if (kind === 'frame-time') {
            observeLoad(loads, e.message);
            observeRebuild(rebuilds, e);
        }
        if (kind === 'design') observeDesign(editor, e);
        if (kind === 'display') keep(display, e, 1);
        if (kind === 'benchmark' || kind === 'tv-benchmark') keep(benchmarks, e, 3);
        if (kind === 'session') tv.previous = tv.streak = 0;
        if (kind === 'tv-benchmark') observeTV(tv, e);
        if (kind === 'pace' || kind === 'coaching') keep(pace, e, 4);
        if (kind === 'stunt') keep(impacts, e, 4);
        if (kind === 'session') {
            stint = newStint(e);
            keep(stints, stint, 3);
        }
        if (['lap', 'pit', 'end', 'briefing'].includes(kind)) {
            if (!stint) {
                stint = newStint();
                keep(stints, stint, 3);
            }
            if (kind === 'briefing') briefing(stint, e);
            else keep(kind === 'lap' ? stint.laps : stint.events, e, 3);
            if (kind === 'end') stint = undefined;
        }
        if (kind === 'marker') keep(markers, e, 5);
        if (kind === 'sector') keep(sectors, e, 3);
        if (kind === 'heat') keep(heat, e, 3);
        if (kind === 'tyres') tyrePeaks(peaks, e);
        if (['flag', 'radio', 'board'].includes(kind)) keep(control, e, 6);
        if (kind === 'impact') keep(impacts, e, 4);
        if (kind === 'recovery') keep(recovery, e, 6);
        if (kind === 'audio') keep(audio, e, 1);
        const g = reading(e.message.match(/(?:^|\s)peakG=(\S+)/)?.[1]);
        if (g !== undefined && (peakG === undefined || g > peakG)) peakG = g;
        if (['sample', 'driver', 'heat', 'tyres'].includes(kind)) {
            const temperature = reading(e.message.match(/(?:^|\s)tyreC=(\S+)/)?.[1]);
            if (temperature !== undefined && (!hottest || temperature > hottest.temperature))
                hottest = { temperature, ms: e.ms, kind };
        }

        // Keep separate limits so a burst of repeated warnings never hides a crash.
        const list = issues.get(kind);
        if (list) {
            const previous = list.at(-1);
            if (previous?.entry.message === e.message) {
                previous.count++;
                previous.entry = e;
                previous.before = [action, sample];
                previous.after = undefined;
            } else keep(list, { entry: e, count: 1, before: [action, sample] }, 2);
        } else {
            for (const items of issues.values()) for (const item of items) item.after ??= e;
            if (kind === 'sample') {
                sample = e;
                observeSample(samples, e.message);
                if (stint) observeSample(stint.samples, e.message);
            } else if (!['startup', 'exit'].includes(kind)) action = e;
            keep(recent, e, 3);
        }
    }
    const topRejections = [...editor.rejectionReasons.entries()].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0]));
    return {
        file, counts, stints, markers, recent, sectors, heat, peaks, control, impacts, recovery, audio,
        display, pace, benchmarks, tv, editor: { ...editor, topRejections }, rebuilds, peakG, hottest,
        issues, first, startup, last, skipped, ended: !brokenTail && last?.kind === 'exit', samples, loads
    };
}

function formatText(data) {
    const {
        file, counts, stints, markers, recent, sectors, heat, peaks, control, impacts, recovery, audio,
        display, pace, benchmarks, tv, editor, rebuilds, peakG, hottest, issues, first, startup, last,
        skipped, ended, samples, loads
    } = data;
    const count = (key, label = key) => (counts[key] || 0) + ' ' + label + (counts[key] === 1 ? '' : 's');
    const output = [
        'Run  ' + safe(basename(file)) + (first ? '  ·  ' + new Date(first.utc).toISOString() : ''),
        'Build  ' + (startup ? safe(startup.message, 1024) : 'unavailable'),
        'Elapsed  ' + (last ? time(last.ms) : 'unknown') + '  ·  ' +
            (ended ? 'exit recorded  ·  ' + safe(last.message) : 'no final exit — interrupted or still running'),
        [count('session', 'stint'), count('lap', 'lap event'), count('pit', 'pit event'), count('marker')].join('  ·  '),
        [count('error'), count('warning'), count('stall')].join('  ·  ')
    ];
    if (samples.low !== undefined) output.push(sampleSummary(samples));
    for (const [kind, load] of loads)
        output.push(`Load · ${kind}  first ${load.first}` +
            (load.later ? `  ·  slowest of ${load.later} later ${load.slowest.label}` : ''));
    if (skipped) output.push('Skipped ' + skipped + ' malformed or incomplete line(s).');
    if (peakG !== undefined)
        output.push('Peak driving load  ' + peakG.toFixed(2) + ' g  ·  ' +
            [count('driver-error','AI correction'),count('board','board hit'),count('impact')].join('  ·  '));
    if (display.length) output.push('Last display settings', ...display.map(row));
    if (benchmarks.length) output.push('3D benchmark results', ...benchmarks.map(row));
    if (tv.windows) output.push(
        `TV benchmark  ${tv.below}/${tv.windows} ten-second windows below 40 FPS  ·  longest streak ${tv.longest}`,
        `Lowest TV average  ${tv.lowest.fps} FPS ending at ${time(tv.lowest.ms)}  ·  worst window p95 ${tv.p95} ms  ·  p99 ${tv.p99} ms`);
    if (counts['tv-benchmark'] > tv.invalid) output.push(
        `All TV samples  ${tv.cuts} cuts  ·  frames ≥50 ms ${tv.slow}  ·  longest frame ${tv.max} ms`);
    if (tv.invalid) output.push(`Skipped ${tv.invalid} incomplete TV sample(s).`);
    if (pace.length) output.push('Pit wall orders and driving advice', ...pace.map(row));
    if (impacts.length) output.push('Recent impacts', ...impacts.map(row));
    if (recovery.length) output.push('Incident replay and recovery', ...recovery.map(row));
    if (audio.length) output.push('Last mix adjustment', ...audio.map(row));
    if (control.length) output.push('Race control and pit radio', ...control.map(row));
    if (editor.total) {
        const parts = [
            `${editor.total} event${editor.total === 1 ? '' : 's'}`,
            `${editor.rejected} rejected`,
            `${editor.undos} undo${editor.undos === 1 ? '' : 's'}`,
            `${editor.redos} redo${editor.redos === 1 ? '' : 's'}`
        ];
        if (editor.undoChurn) parts.push(`${editor.undoChurn} immediate undo${editor.undoChurn === 1 ? '' : 's'} (≤5 s)`);
        output.push('Editor activity  ' + parts.join('  ·  '));
        if (editor.topRejections.length)
            output.push('Top editor rejections  ' + editor.topRejections.slice(0, 3)
                .map(([reason, n]) => `${reason} (×${n})`).join('  ·  '));
        output.push('Recent editor actions', ...editor.recent.map(row));
    }
    if (rebuilds.count) {
        const w = rebuilds.worst;
        output.push(`Slow editor rebuilds  ${rebuilds.count} (≥16 ms)  ·  worst ${w.totalMs.toFixed(2)} ms` +
            ` (geom ${w.geometryMs.toFixed(2)} ms, world ${w.worldMs.toFixed(2)} ms, details ${w.detailsMs.toFixed(2)} ms, points=${w.points})`);
    }
    if (stints.length) output.push('Recent stints', ...stints.flatMap(stintRows));
    if (sectors.length) output.push('Recent sector crossings  ·  ' + count('sector', 'split'), ...sectors.map(row));
    if (hottest) output.push('Highest logged tyre temperature  ' + hottest.temperature + ' °C  ·  ' +
        time(hottest.ms) + '  ·  ' + hottest.kind);
    if (heat.length) output.push('Recent heat events  ·  ' + count('heat', 'event'), ...heat.map(row));
    if (peaks.size) {
        output.push('Peak tyre inputs and simultaneous normalized mix gains (0–1)');
        for (const channel of channels) {
            const peak = peaks.get(channel);
            if (!peak) continue;
            output.push([time(peak.ms).padStart(10) + '  ' + channel.padEnd(7) + peak.input.toFixed(2),
                'gain ' + (peak.gain?.toFixed(2) ?? 'unavailable'), ...peak.details].join('  ·  '));
        }
    } else if (counts.tyres) output.push('Tyre readings  No positive contact or scrub values recorded.');
    else output.push('Tyre readings  No tyre events recorded. Older builds may omit these readings.');
    if (markers.length) output.push('Recent F8 markers', ...markers.map(row));
    const context = new Map();
    for (const item of [...issues.values()].flat()) {
        for (const e of [...item.before, item.entry, item.after].filter(Boolean))
            context.set(e, e === item.entry && item.count > 1 ? '  ×' + item.count : '');
    }
    if (context.size) output.push('Recent problems and context',
        ...[...context.keys()].sort(byTime).map(e => row(e) + context.get(e)));
    const tail = recent.filter(e => !context.has(e));
    if (!ended && tail.length) output.push('Last activity', ...tail.map(row));
    return output.join('\n');
}

function formatJson(data) {
    const { counts, tv, editor, rebuilds, first, startup, last, skipped, ended, samples, loads } = data;
    const build = startup?.message.match(/\(([0-9]+(?:\.[0-9]+){1,3}-[0-9]{8}\.[0-9]{6})\)/)?.[1] ?? null;
    return {
        startedUtc: first ? new Date(first.utc).toISOString() : null,
        build,
        elapsedMs: last ? last.ms : 0,
        ended,
        skipped,
        counts: {
            stints: counts.session || 0,
            laps: counts.lap || 0,
            pits: counts.pit || 0,
            markers: counts.marker || 0,
            errors: counts.error || 0,
            warnings: counts.warning || 0,
            stalls: counts.stall || 0,
            design: counts.design || 0
        },
        fps: samples.low !== undefined ? {
            low: samples.low,
            longestFrameMs: samples.longest,
            p95Ms: samples.p95Ms ?? null,
            p99Ms: samples.p99Ms ?? null
        } : null,
        loads: Object.fromEntries([...loads.entries()].map(([k, v]) => [k, {
            first: v.first,
            later: v.later,
            slowest: v.slowest?.label ?? null
        }])),
        tv: tv.windows ? {
            windows: tv.windows,
            below40: tv.below,
            longestStreak: tv.longest,
            lowestFps: tv.lowest.fps,
            p95Ms: tv.p95,
            p99Ms: tv.p99,
            cuts: tv.cuts,
            framesOver50ms: tv.slow,
            maxFrameMs: tv.max
        } : null,
        editor: {
            total: editor.total,
            rejected: editor.rejected,
            undos: editor.undos,
            redos: editor.redos,
            undoChurn: editor.undoChurn,
            categories: Object.fromEntries(editor.categories),
            topRejections: editor.topRejections.slice(0, 5).map(([reason, count]) => ({ reason, count })),
            slowRebuilds: rebuilds.count ? {
                count: rebuilds.count,
                worstTotalMs: rebuilds.worst.totalMs,
                worstGeometryMs: rebuilds.worst.geometryMs,
                worstWorldMs: rebuilds.worst.worldMs,
                worstDetailsMs: rebuilds.worst.detailsMs,
                worstPoints: rebuilds.worst.points
            } : null
        }
    };
}

async function main(args) {
    let path, count = 1, json = false;
    for (let i = 0; i < args.length; i++) {
        const arg = args[i];
        if (arg === '--help' || arg === '-h') {
            console.log(usage + '\nReads the newest local run by default in ' + safe(defaultRuns));
            return;
        }
        if (arg === '--json') json = true;
        else if (arg === '--last' && /^[1-9]\d*$/.test(args[i + 1]) && Number.isSafeInteger(Number(args[i + 1])))
            count = Number(args[++i]);
        else if (!path && !arg.startsWith('-')) path = arg;
        else { console.error(usage); process.exitCode = 2; return; }
    }
    const files = newest(path || defaultRuns, count);
    if (!files.length) {
        console.error('No local playtest logs found at ' + safe(path || defaultRuns));
        process.exitCode = 1;
        return;
    }
    if (json) {
        const results = [];
        for (const file of files) {
            try { results.push(formatJson(await analyze(file))); }
            catch (error) { failed(error); }
        }
        if (results.length)
            console.log(JSON.stringify(count === 1 ? results[0] : results, null, 2));
        return;
    }
    for (const file of files) {
        try { console.log(formatText(await analyze(file)) + '\n'); }
        catch (error) { failed(error); }
    }
}

function failed(error) {
    console.error('Cannot review playtest logs. ' + safe(error.message));
    process.exitCode = 1;
}
await main(process.argv.slice(2)).catch(failed);
