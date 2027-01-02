// A Windows-only preview can sit alongside the last published desktop builds.
// Derive its exact asset name from the release link, never from the ZIP itself.
export function previewDownload(readme, version) {
    const tags = new Set([...readme.matchAll(/\]\(https:\/\/github\.com\/KodeFoxx-Projects\/Kf\.Track[lL]ab\/releases\/tag\/(v[^\s)]+-preview\.[^\s)]+)\)/g)]
        .map(match => match[1]));
    if (!tags.size) return null;
    const [tag] = tags;
    const number = tag.split('-preview.')[1];
    if (tags.size !== 1 || !/^[1-9]\d*$/.test(number) || tag !== 'v'+version+'-preview.'+number)
        throw new Error('Expected one preview tag for the active version');
    return tag+'/TrackLab-'+version+'-Preview-'+number+'-Win64.zip';
}
