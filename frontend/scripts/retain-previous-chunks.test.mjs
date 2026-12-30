import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { mkdtempSync, readFileSync, readdirSync, writeFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';

test('retain one prior release without overwriting current files or copying unrelated data', (t) => {
  const script = fileURLToPath(new URL('./retain-previous-chunks.mjs', import.meta.url));
  const folder = () => {
    const dir = mkdtempSync(join(tmpdir(), 'kvitton-chunks-'));
    t.after(() => rmSync(dir, { recursive: true, force: true }));
    return dir;
  };
  const old = folder(),
    current = folder(),
    next = folder();
  const copy = (a, b) => execFileSync(process.execPath, [script, a, b]);
  copy(old, current);
  const manifest = (dir, names) => {
    const hashTable = {};
    for (const name of names) {
      hashTable['/projects/kvitton/' + name] = createHash('sha1').update(name).digest('hex');
      writeFileSync(join(dir, name), name);
    }
    writeFileSync(join(dir, 'ngsw.json'), JSON.stringify({ hashTable }));
  };
  manifest(old, [
    'chunk-previous.js',
    'chunk-change.js',
    'chunk-current.js',
    'index.html',
    'private.txt',
  ]);
  writeFileSync(join(old, 'chunk-change.js'), 'changed');
  manifest(current, ['chunk-current.js']);
  writeFileSync(join(current, 'chunk-current.js'), 'new content');
  copy(old, current);
  assert.deepEqual(readdirSync(current).sort(), [
    'chunk-current.js',
    'chunk-previous.js',
    'ngsw.json',
  ]);
  assert.equal(readFileSync(join(current, 'chunk-current.js'), 'utf8'), 'new content');
  copy(current, next);
  assert.ok(!readdirSync(next).includes('chunk-previous.js'));
});
