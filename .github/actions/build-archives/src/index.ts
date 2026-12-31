/**
 * Packs, uploads and deletes the build-output archives that .github/ci/test-groups.json names, one at a time, so that
 * the runner's disk holds one archive at a time. Each archive is a zstd-compressed tar made at the workspace root,
 * holding the bin/Release and obj directories of its projects; the fetch-build action extracts it again.
 */
import { DefaultArtifactClient } from '@actions/artifact';
import * as core from '@actions/core';
import { exec } from '@actions/exec';
import { copyFileSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { posix } from 'node:path';

interface Run {
	project?: string;
	os?: string[];
}

interface Group {
	id: string;
	archive?: string;
	os: string[];
	windowsBuild?: boolean;
	runs: Run[];
}

interface Config {
	notRunOnCi: string[];
	lists: Record<string, string[]>;
	archives: Record<string, string[]>;
	groups: Group[];
}

interface SolutionFilter {
	solution: { projects: string[] };
}

/** Level 12 gives smaller artifacts than the default level 3 for a few minutes of the build job. -T0 uses every core. */
const COMPRESSION = ['-12', '-T0'];

const OUTPUT_FOLDER = 'artifacts/build';

/** Never archived: the packages travel in their own artifact, and the licence of the Db2 client forbids passing it on. */
const EXCLUDED = ['*.nupkg', '*.snupkg', 'IBM.Data.Db2.dll'];

const PACKAGE_FOLDER = 'artifacts/nupkg';

function readJson<T>(path: string): T {
	return JSON.parse(readFileSync(path, 'utf8').replace(/^\uFEFF/, '')) as T;
}

function solutionProjects(solution: string): string[] {
	return readJson<SolutionFilter>(solution).solution.projects.map((project) => project.replaceAll('\\', '/'));
}

/** Gathers the packages that a Release build left beside the projects and uploads them as the artifact 'nupkg'. */
async function uploadPackages(client: DefaultArtifactClient, solution: string): Promise<void> {
	mkdirSync(PACKAGE_FOLDER, { recursive: true });
	const packages = solutionProjects(solution)
		.map((project) => posix.join(posix.dirname(project), 'bin/Release'))
		.filter((folder) => existsSync(folder))
		.flatMap((folder) =>
			readdirSync(folder)
				.filter((file) => file.endsWith('.nupkg'))
				.map((file) => {
					const target = posix.join(PACKAGE_FOLDER, file);
					copyFileSync(posix.join(folder, file), target);
					return target;
				}),
		);
	if (packages.length === 0) {
		throw new Error(`The build of ${solution} left no package: does Release still pack on build?`);
	}

	core.info(`nupkg: ${packages.length} package(s)`);
	await client.uploadArtifact('nupkg', packages, PACKAGE_FOLDER);
}

/** Fails when a test project of the solution filter is run by no group: it would be built and then never tested. */
function checkEveryTestProjectIsRun(config: Config, solution: string): void {
	const run = new Set(config.groups.flatMap((group) => group.runs.map((entry) => entry.project)));
	const libraries = new Set(Object.values(config.lists).flat());
	const missing = solutionProjects(solution)
		.filter((project) => project.startsWith('test/') && project.endsWith('.Tests.csproj'))
		.filter((project) => !run.has(project) && !libraries.has(project) && !config.notRunOnCi.includes(project));
	if (missing.length > 0) {
		throw new Error(`No group of the CI config runs these test projects of ${solution}: ${missing.join(', ')}`);
	}
}

/** The names of the archives that the build of an operating system has to produce. */
function archivesOf(config: Config, os: string): string[] {
	const consumers = config.groups.filter(
		(group) => group.archive !== undefined && (os === 'linux' ? group.os.includes('linux') : group.windowsBuild === true),
	);
	return [...new Set(consumers.map((group) => group.archive as string))];
}

/** The projects of one archive: those its groups run, and the shared lists it includes. */
function projectsOf(config: Config, archive: string, os: string): string[] {
	const run = config.groups
		.filter((group) => group.archive === archive)
		.flatMap((group) => group.runs)
		.filter((entry) => entry.project !== undefined && (entry.os === undefined || entry.os.includes(os)))
		.map((entry) => entry.project as string);
	const included = (config.archives[archive] ?? []).flatMap((list) => {
		const projects = config.lists[list];
		if (projects === undefined) {
			throw new Error(`Archive '${archive}' includes the list '${list}', which the CI config does not define.`);
		}
		return projects;
	});
	return [...new Set([...run, ...included])];
}

/** Writes the zstd-compressed tar of the folders that the list file names. */
async function pack(file: string, list: string): Promise<void> {
	const members = [...EXCLUDED.map((pattern) => `--exclude=${pattern}`), '-T', list];
	// On Windows a pipe between tar and zstd can hang, so the tar file is written first.
	if (process.platform === 'win32') {
		const tar = file.replace(/\.zst$/, '');
		await exec('tar', ['-cf', tar, ...members]);
		await exec('zstd', [...COMPRESSION, '--quiet', '--force', '--rm', '-o', file, tar]);
		return;
	}

	await exec('tar', [`--use-compress-program=zstd ${COMPRESSION.join(' ')}`, '-cf', file, ...members]);
}

async function main(): Promise<void> {
	const os = core.getInput('os', { required: true });
	const solution = core.getInput('solution', { required: true });
	const config = readJson<Config>(core.getInput('config', { required: true }));
	checkEveryTestProjectIsRun(config, solution);

	mkdirSync(OUTPUT_FOLDER, { recursive: true });
	const client = new DefaultArtifactClient();
	const built = new Set(solutionProjects(solution));
	for (const archive of archivesOf(config, os)) {
		const name = `build-${os}-${archive}`;
		const projects = projectsOf(config, archive, os);
		// A filter of one product builds nothing of the archives of the others.
		if (!projects.some((project) => built.has(project))) {
			continue;
		}

		const folders = projects
			.flatMap((project) => ['bin/Release', 'obj'].map((sub) => posix.join(posix.dirname(project), sub)))
			.filter((folder) => existsSync(folder));
		if (folders.length === 0) {
			throw new Error(`Archive '${name}' has no build output: were its projects built in Release?`);
		}

		const list = posix.join(OUTPUT_FOLDER, `${name}.txt`);
		const file = posix.join(OUTPUT_FOLDER, `${name}.tar.zst`);
		writeFileSync(list, `${folders.join('\n')}\n`);
		await pack(file, list);
		core.info(`${name}: ${Math.round(statSync(file).size / 1024 / 1024)} MB from ${projects.length} project(s)`);
		await client.uploadArtifact(name, [file], OUTPUT_FOLDER, { compressionLevel: 0, retentionDays: 1 });
		rmSync(file);
	}

	// Only the Linux build's packages are published.
	if (os === 'linux' && core.getInput('packages') !== 'false') {
		await uploadPackages(client, solution);
	}
}

main().catch((error: unknown) => {
	core.setFailed(error instanceof Error ? error.message : String(error));
});
