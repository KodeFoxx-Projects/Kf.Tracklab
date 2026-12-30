// Compare a candidate track-benchmark.mjs summary.json against a baseline file or folder.
// Matches valid rows by (os, gpu, renderer, quality, resolution, route) and flags FPS, p95 and over50 regressions.
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, resolve } from 'node:path';

function usage() {
    console.error(
        'Usage: node tools/compare_benchmarks.mjs <candidate.json> <baseline.json|dir> ' +
        '[--fps-threshold 5] [--p95-threshold 10] [--over50-delta 2] [--allow-unmatched] [--json]'
    );
    process.exit(2);
}

function parseArgs(argv) {
    const positional = [];
    const opts = {
        fpsThreshold: 5,
        p95Threshold: 10,
        over50Delta: 2,
        allowUnmatched: false,
        asJson: false,
    };
    for (let i = 0; i < argv.length; i++) {
        const arg = argv[i];
        if (arg === '--json') opts.asJson = true;
        else if (arg === '--allow-unmatched') opts.allowUnmatched = true;
        else if (arg === '--fps-threshold' && i + 1 < argv.length) opts.fpsThreshold = Number(argv[++i]);
        else if (arg === '--p95-threshold' && i + 1 < argv.length) opts.p95Threshold = Number(argv[++i]);
        else if (arg === '--over50-delta' && i + 1 < argv.length) opts.over50Delta = Number(argv[++i]);
        else if (arg.startsWith('--')) usage();
        else positional.push(arg);
    }
    if (positional.length !== 2 || ![opts.fpsThreshold, opts.p95Threshold, opts.over50Delta].every(Number.isFinite)) {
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
    const os = row.device?.os ?? 'unknown-os';
    const gpu = row.device?.name ?? 'unknown-gpu';
    const renderer = row.renderer ?? row.device?.method ?? 'unknown-renderer';
    const quality = row.profile ?? 'unknown-quality';
    const resolution = row.output ?? 'unknown-res';
    const weather = row.pass ?? (Number(row.rain) > 0 ? 'wet' : 'dry');
    const route = `${row.venue ?? 'unknown'}/${row.camera ?? 'unknown'}/${weather}/car${row.car ?? '0'}`;
    return { os, gpu, renderer, quality, resolution, route };
}

function tupleKey(tuple) {
    return [tuple.os, tuple.gpu, tuple.renderer, tuple.quality, tuple.resolution, tuple.route].join(' | ');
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
const candidateRows = extractRows(candidatePath).filter(r => r && r.valid === true);
const baselineIndex = new Map();
for (const file of collectJsonFiles(baselinePath)) {
    for (const row of extractRows(file)) {
        if (!row || row.valid !== true) continue;
        // Later sorted files win so the latest baseline for each tuple is used.
        baselineIndex.set(tupleKey(matchTuple(row)), row);
    }
}

const comparisons = [];
const unmatched = [];
for (const row of candidateRows) {
    const tuple = matchTuple(row);
    const key = tupleKey(tuple);
    const base = baselineIndex.get(key);
    if (!base) {
        unmatched.push(tuple);
        continue;
    }
    comparisons.push(comparePair(base, row, opts));
}

const regressions = comparisons.filter(c => c.regressed);
const ok = regressions.length === 0 && (opts.allowUnmatched || comparisons.length > 0);
const report = {
    ok,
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
            console.log(`  - ${tupleKey(u)}`);
        }
    }
}

process.exit(ok ? 0 : 1);
