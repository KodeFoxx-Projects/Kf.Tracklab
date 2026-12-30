// Compare a candidate track-benchmark.mjs summary.json against a baseline file or folder.
// Compare complete runs from a single baseline file, never a mix of different builds.
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, resolve } from 'node:path';

function usage() {
    console.error(
        'Usage: node tools/compare_benchmarks.mjs <candidate.json> <baseline.json|dir> ' +
        '[--fps-threshold 5] [--p95-threshold 10] [--over50-delta 2] [--json]'
    );
    process.exit(2);
}

function parseArgs(argv) {
    const positional = [];
    const opts = {
        fpsThreshold: 5,
        p95Threshold: 10,
        over50Delta: 2,
        asJson: false,
    };
    for (let i = 0; i < argv.length; i++) {
        const arg = argv[i];
        if (arg === '--json') opts.asJson = true;
        else if (arg === '--fps-threshold' && i + 1 < argv.length) opts.fpsThreshold = Number(argv[++i]);
        else if (arg === '--p95-threshold' && i + 1 < argv.length) opts.p95Threshold = Number(argv[++i]);
        else if (arg === '--over50-delta' && i + 1 < argv.length) opts.over50Delta = Number(argv[++i]);
        else if (arg.startsWith('--')) usage();
        else positional.push(arg);
    }
    if (positional.length !== 2 || ![opts.fpsThreshold, opts.p95Threshold, opts.over50Delta].every(n => Number.isFinite(n) && n >= 0)) {
        usage();
    }
    return { candidatePath: resolve(positional[0]), baselinePath: resolve(positional[1]), opts };
}

function extractRows(filePath) {
    const parsed = JSON.parse(readFileSync(filePath, 'utf8'));
    if (Array.isArray(parsed)) return parsed;
    if (parsed && Array.isArray(parsed.rows)) return parsed.rows;
    if (parsed && Array.isArray(parsed.summary)) return parsed.summary;
    return [];
}

function collectJsonFiles(targetPath) {
    const info = statSync(targetPath);
    if (info.isFile()) return [targetPath];
    const files = [];
    const walk = dir => {
        for (const entry of readdirSync(dir, { withFileTypes: true })) {
            const full = join(dir, entry.name);
            if (entry.isDirectory()) walk(full);
            else if (entry.isFile() && entry.name.endsWith('.json')) files.push(full);
        }
    };
    walk(targetPath);
    files.sort();
    return files;
}

function matchTuple(row) {
    const { os, name: gpu, driver, api, vendor } = row.device;
    const { renderer, profile: quality, output: resolution, internal, msaa, vsync, seconds, targetFps,
        focus, shadows, flares, filter, warmWet, warmGlint, rain, car } = row;
    const route = `${row.venue}/${row.camera}/${row.pass ?? (rain ? 'wet' : 'dry')}/car${car}`;
    return { os, gpu, driver, api, vendor, renderer, quality, resolution, internal, msaa, vsync,
        seconds, targetFps, focus, shadows, flares, filter, renderStats: row.drawSamples !== undefined,
        recovery: row.returnedToGarage === true, warmWet, warmGlint, rain, route };
}

function matrix(rows) {
    // The runner saves after every pass. Two interrupted runs with the same
    // prefix must never count as a complete comparison.
    const first = rows[0];
    if (!first || rows.some(r => !r || r.valid !== true || !r.build || r.build !== first.build ||
        !r.device || r.renderer !== r.device.method ||
        ![r.device.os, r.device.name, r.device.driver, r.device.api, r.device.vendor,
            r.renderer, r.profile, r.output, r.internal, r.msaa, r.vsync, r.filter].every(v => typeof v === 'string' && v.trim()) ||
        ![r.focus, r.shadows, r.flares, r.warmWet, r.warmGlint, r.meanMet, r.p95Met].every(v => v === 'True' || v === 'False') ||
        ![r.seconds, r.targetFps, r.avgFps, r.p95Ms].every(v => Number.isFinite(Number(v)) && Number(v) > 0) ||
        !Number.isSafeInteger(r.over50) || r.over50 < 0 || !/^[0-4]$/.test(r.car))) return null;

    const special = first.pass !== undefined;
    const venues = special ? ['Zolder'] : rows.some(r => r.venue === 'Kyalami')
        ? ['Zolder', 'Kyalami', 'Spa'] : ['Heathrow', 'Antwerp', 'Spa'];
    const expected = new Set();
    for (const venue of venues)
        for (const camera of special ? ['tv'] : ['chase', 'tv'])
            for (const pass of special ? ['wet', first.returnedToGarage ? 'repeat' : 'primed', 'dry'] : ['dry', 'wet'])
                expected.add(`${venue}/${camera}/${pass}`);

    const result = new Map();
    for (const row of rows) {
        const pass = row.pass ?? (row.rain ? 'wet' : 'dry');
        if ((row.pass !== undefined) !== special || row.rain !== (pass === 'dry' ? 0 : 3) ||
            row.returnedToGarage !== first.returnedToGarage ||
            !expected.delete(`${row.venue}/${row.camera}/${pass}`)) return null;
        result.set(JSON.stringify(matchTuple(row)), row);
    }
    return expected.size ? null : result;
}

function pctDelta(before, after) {
    if (!Number.isFinite(before) || before === 0 || !Number.isFinite(after)) return null;
    return ((after - before) / before) * 100;
}

function comparePair(base, cand, opts) {
    const baseFps = Number(base.avgFps);
    const candFps = Number(cand.avgFps);
    const baseP95 = Number(base.p95Ms);
    const candP95 = Number(cand.p95Ms);
    const baseOver50 = Number(base.over50);
    const candOver50 = Number(cand.over50);

    const fpsPct = pctDelta(baseFps, candFps);
    const p95Pct = pctDelta(baseP95, candP95);
    const over50Diff = candOver50 - baseOver50;

    const reasons = [];
    if (fpsPct !== null && fpsPct < -opts.fpsThreshold) {
        reasons.push(`avgFps dropped ${fpsPct.toFixed(1)}% (${baseFps.toFixed(1)} -> ${candFps.toFixed(1)})`);
    }
    if (base.meanMet === 'True' && cand.meanMet === 'False') {
        reasons.push(`meanMet regressed True -> False (${candFps.toFixed(1)} FPS)`);
    }
    if (p95Pct !== null && p95Pct > opts.p95Threshold) {
        reasons.push(`p95Ms rose +${p95Pct.toFixed(1)}% (${baseP95.toFixed(2)} -> ${candP95.toFixed(2)} ms)`);
    }
    if (base.p95Met === 'True' && cand.p95Met === 'False') {
        reasons.push(`p95Met regressed True -> False (${candP95.toFixed(2)} ms)`);
    }
    if (Number.isFinite(over50Diff) && over50Diff > opts.over50Delta) {
        reasons.push(`over50 rose +${over50Diff} (${baseOver50} -> ${candOver50})`);
    }

    return {
        key: matchTuple(cand),
        baselineBuild: base.build ?? 'unknown',
        candidateBuild: cand.build ?? 'unknown',
        avgFps: { base: baseFps, cand: candFps, pct: fpsPct === null ? null : Number(fpsPct.toFixed(2)) },
        p95Ms: { base: baseP95, cand: candP95, pct: p95Pct === null ? null : Number(p95Pct.toFixed(2)) },
        over50: { base: baseOver50, cand: candOver50, delta: over50Diff },
        regressed: reasons.length > 0,
        reasons,
    };
}

const { candidatePath, baselinePath, opts } = parseArgs(process.argv.slice(2));
const candidate = matrix(extractRows(candidatePath));
let baseline;
if (candidate) {
    for (const file of collectJsonFiles(baselinePath).reverse()) {
        if (file === candidatePath) continue;
        const index = matrix(extractRows(file));
        if (index && index.size === candidate.size && [...candidate.keys()].every(key => index.has(key))) {
            baseline = index;
            break;
        }
    }
}
const error = !candidate ? 'Invalid or incomplete candidate matrix. Check all rows and device settings.'
    : !baseline ? 'No complete baseline matrix with matching routes, device and render settings.' : null;
const comparisons = baseline ? [...candidate].map(([key, row]) => comparePair(baseline.get(key), row, opts)) : [];
const unmatched = candidate && !baseline ? [...candidate.values()].map(matchTuple) : [];
const regressions = comparisons.filter(c => c.regressed);
const ok = !error && regressions.length === 0;
const report = {
    ok,
    error,
    matched: comparisons.length,
    unmatched: unmatched.length,
    regressions: regressions.length,
    thresholds: {
        fpsDropPct: opts.fpsThreshold,
        p95RisePct: opts.p95Threshold,
        over50Delta: opts.over50Delta,
    },
    comparisons,
    unmatchedTuples: unmatched,
};

if (opts.asJson) {
    console.log(JSON.stringify(report, null, 2));
} else {
    if (error) console.error(error);
    console.log(
        `Matched ${comparisons.length} valid benchmark row(s), ` +
        `${unmatched.length} unmatched, ${regressions.length} regression(s).`
    );
    for (const c of comparisons) {
        const status = c.regressed ? 'REGRESS' : 'OK     ';
        const fpsDelta = c.avgFps.pct === null ? 'n/a' : `${c.avgFps.pct >= 0 ? '+' : ''}${c.avgFps.pct.toFixed(1)}%`;
        const p95Delta = c.p95Ms.pct === null ? 'n/a' : `${c.p95Ms.pct >= 0 ? '+' : ''}${c.p95Ms.pct.toFixed(1)}%`;
        const o50Delta = `${c.over50.delta >= 0 ? '+' : ''}${c.over50.delta}`;
        console.log(
            `${status} ${c.key.route} [${c.key.renderer} ${c.key.quality} ${c.key.resolution}] ` +
            `FPS ${c.avgFps.base.toFixed(1)}->${c.avgFps.cand.toFixed(1)} (${fpsDelta}) | ` +
            `p95 ${c.p95Ms.base.toFixed(2)}->${c.p95Ms.cand.toFixed(2)}ms (${p95Delta}) | ` +
            `over50 ${c.over50.base}->${c.over50.cand} (${o50Delta})`
        );
        for (const reason of c.reasons) console.log(`        -> ${reason}`);
    }
    if (unmatched.length > 0) {
        console.log('Unmatched candidate rows:');
        for (const u of unmatched) {
            console.log(`  - ${u.route}`);
        }
    }
}

process.exit(ok ? 0 : 1);
