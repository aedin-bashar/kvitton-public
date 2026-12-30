import { copyFileSync, existsSync, readFileSync, constants } from 'node:fs';
import { join } from 'node:path';
import { createHash } from 'node:crypto';

// Only the previous manifest counts. Files retained by an earlier release expire here.
const [previous, output] = process.argv.slice(2);
const manifest = join(previous, 'ngsw.json');
if (existsSync(manifest)) {
  const { hashTable } = JSON.parse(readFileSync(manifest, 'utf8'));
  let retained = 0;
  for (const [url, hash] of Object.entries(hashTable)) {
    const name = url.split('/').pop();
    if (!/^(chunk|worker)-[\w-]+\.js$/.test(name)) continue;
    const source = join(previous, name);
    const target = join(output, name);
    if (existsSync(target) || !existsSync(source)) continue;
    // Angular's manifest uses SHA-1 for content matching.
    if (createHash('sha1').update(readFileSync(source)).digest('hex') !== hash) continue;
    copyFileSync(source, target, constants.COPYFILE_EXCL);
    retained++;
  }
  console.log('Retained previous Angular chunks:', retained);
}
