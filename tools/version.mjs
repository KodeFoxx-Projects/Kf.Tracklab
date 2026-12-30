// Stamp once per release. Checks and exports only read the committed stamp.
// Version and channel live in tools/release.json (supports M.m, M.m.p, M.m.p.r).
import { readFileSync, writeFileSync } from 'node:fs';

const path = name => new URL('../' + name, import.meta.url);
const read = name => readFileSync(path(name), 'utf8');

function parseVersion(raw) {
    if (typeof raw !== 'string' || !/^\d+(?:\.\d+){1,3}$/.test(raw))
        throw new Error('Version must have 2 to 4 numeric segments (e.g. 0.7, 0.7.1, 1.2.0.1): ' + raw);
    const parts = raw.split('.').map(Number);
    if (parts.some(n => !Number.isInteger(n) || n < 0 || n > 65535))
        throw new Error('Version segments must be integers in 0–65535: ' + raw);
    const [major, minor, patch = 0, revision = null] = parts;
    return { raw, parts, major, minor, patch, revision };
}

const release = JSON.parse(read('tools/release.json'));
const parsed = parseVersion(release.version);
const series = parsed.raw;
if (!['Development', 'Release'].includes(release.channel))
    throw new Error('tools/release.json channel must be Development or Release');
if (release.releaseBranch !== 'release/' + series)
    throw new Error(`tools/release.json releaseBranch must be release/${series}`);
if (release.qaBranch !== 'qa/' + series)
    throw new Error(`tools/release.json qaBranch must be qa/${series}`);
if (release.mainQaBranch !== 'qa/main')
    throw new Error('tools/release.json mainQaBranch must be qa/main');

const version = `${release.channel} ${series}`;
const profileSeries = release.profileSeries || `${parsed.major}.${parsed.minor}`;
parseVersion(profileSeries);
// Give Godot a clean root before its first log or cache access. Build numbers
// change within a series, but saves must survive the next preview or patch.
const profile = `TrackLab-${profileSeries}/${release.channel === 'Release' ? 'Release' : 'Preview'}`;
const timeZone = release.timeZone || 'Europe/Brussels';
const command = process.argv[2] ?? 'check';
if (!['stamp', 'check', 'manifest'].includes(command) || process.argv.length > 3) {
    console.error('Usage: node tools/version.mjs [stamp|check|manifest]');
    process.exit(2);
}

function brusselsTime() {
    const format = new Intl.DateTimeFormat('en-GB', {
        timeZone, hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit',
        hour: '2-digit', minute: '2-digit', second: '2-digit'
    });
    const p = Object.fromEntries(format.formatToParts(new Date()).map(x => [x.type, x.value]));
    return `${p.year}${p.month}${p.day}.${p.hour}${p.minute}${p.second}`;
}

const project = read('project.godot');
const presets = read('export_presets.cfg');
const oldId = project.match(/^config\/build_id="([^"]*)"$/m)?.[1];
const previous = Number(project.match(/^config\/build_number=(\d+)$/m)?.[1]);
const stamp = command === 'stamp';
const id = stamp ? `${series}-${brusselsTime()}` : oldId;
const number = previous + (stamp ? 1 : 0);

if (!id?.startsWith(series + '-') || !/^\d{8}\.\d{6}$/.test(id.slice(series.length + 1)))
    throw new Error('Missing or invalid build ID in project.godot');
if (stamp && oldId?.startsWith(series + '-') && id <= oldId)
    throw new Error('Brussels timestamp must be newer than ' + oldId);
if (!Number.isInteger(number) || number < 1 || number > 9999)
    throw new Error('Native build number must be in the range 1–9999');

// Keep native package versions numeric. Carry the exact build ID separately.
// macOS CFBundleShortVersionString accepts up to 3 numeric parts (M.m.p).
// Windows PE VS_FIXEDFILEINFO accepts exactly 4 uint16 parts (M.m.p.build or M.m.p.r).
const shortVersion = `${parsed.major}.${parsed.minor}.${parsed.patch}`;
const windowsVersion = parsed.parts.length === 4
    ? `${parsed.major}.${parsed.minor}.${parsed.patch}.${parsed.revision}`
    : `${shortVersion}.${number}`;
const manifest = {
    application: 'Kf.TrackLab', version, buildId: id, buildNumber: number,
    timeZone, releaseBranch: 'release/' + series,
    macOS: { shortVersion, bundleVersion: String(number) },
    windows: { fileVersion: windowsVersion, productVersion: windowsVersion }
};

function settings(contents, fields) {
    for (const [key, value] of Object.entries(fields)) {
        const line = new RegExp('^' + key + '=[^\\r\\n]*', 'gm');
        if (contents.match(line)?.length !== 1) throw new Error('Expected one setting for ' + key);
        contents = contents.replace(line, key + '=' + JSON.stringify(value));
    }
    return contents;
}

const files = {
    'project.godot': settings(project, {
        'config/version': shortVersion, 'config/build_id': id, 'config/build_number': number,
        'config/use_custom_user_dir': true, 'config/custom_user_dir_name': profile,
        'file_logging/log_path': 'user://logs/godot.log'
    }),
    'export_presets.cfg': settings(presets, {
        'application/short_version': shortVersion,
        'application/version': String(number),
        'application/additional_plist_content': `<key>TrackLabBuildID</key><string>${id}</string>`,
        'application/file_version': windowsVersion,
        'application/product_version': windowsVersion,
        'application/file_description': `TrackLab circuit designer - ${version} (${id})`
    }),
    'Editor/BuildInfo.cs': `// Generated by node tools/version.mjs stamp
namespace TrackLab;

public static class BuildInfo
{
    public const string Version = "${version}";
    public const string Id = "${id}";
    public const string Profile = "${profile}";
}
`
};

for (const [name, content] of Object.entries(files)) {
    if (stamp) writeFileSync(path(name), content);
    else if (read(name).replaceAll('\r\n', '\n') !== content.replaceAll('\r\n', '\n'))
        throw new Error(name + ' does not match the release stamp in project.godot');
}
console.log(command === 'manifest' ? JSON.stringify(manifest, null, 2) : id);
