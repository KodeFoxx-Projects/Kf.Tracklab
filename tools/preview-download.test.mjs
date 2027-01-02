import assert from 'node:assert/strict';
import test from 'node:test';
import { previewDownload } from './preview-download.mjs';

const link = tag => '[Windows](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/'+tag+')';

test('a preview tag pins the Windows asset independent of stable downloads', () => {
    const tag = link('v12.3.4-preview.21');
    assert.equal(previewDownload(tag, '12.3.4'), 'v12.3.4-preview.21/TrackLab-12.3.4-Preview-21-Win64.zip');
    assert.equal(previewDownload(link('v12.3'), '12.3.4'), null);
    assert.throws(() => previewDownload(tag, '12.3'));
    assert.throws(() => previewDownload(tag + link('v12.3.4-preview.22'), '12.3.4'));
    assert.throws(() => previewDownload(link('v12.3.4-preview.0'), '12.3.4'));
});
