// Writes dist/licenses.txt: the licence texts of every package of the production dependency tree, all of which the
// bundle may carry. ncc's own --license option misses most ECMAScript module packages.
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const lock = JSON.parse(readFileSync('package-lock.json', 'utf8'));
const sections = [];
for (const [folder, entry] of Object.entries(lock.packages)) {
	if (folder === '' || entry.dev || !existsSync(folder)) {
		continue;
	}
	const manifest = JSON.parse(readFileSync(join(folder, 'package.json'), 'utf8'));
	const texts = readdirSync(folder)
		.filter((file) => /^(licen[cs]e|notice|copying)/i.test(file))
		.sort()
		.map((file) => readFileSync(join(folder, file), 'utf8').replace(/\r\n/g, '\n').trim());
	const license = manifest.license ?? entry.license ?? 'UNKNOWN';
	sections.push(`${manifest.name} ${manifest.version} (${license})\n\n${texts.join('\n\n')}`);
}
writeFileSync('dist/licenses.txt', `${[...new Set(sections)].sort().join('\n\n----\n\n')}\n`);
