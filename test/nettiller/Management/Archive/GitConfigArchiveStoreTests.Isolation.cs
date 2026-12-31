// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Text;

namespace GoldBull.NetTiller.Management.Archive;

// How git is started, and what a repository or its surroundings can make it do. The environment of the host is covered by GitConfigArchiveStoreEnvironmentTests.
public sealed partial class GitConfigArchiveStoreTests
{
	private const string HOOK_CONTROL_VARIABLE = "NETTILLER_RUN_GIT_HOOK_CONTROL";

	[Fact]
	public async Task AddAsync_OfHostileValues_StartsGitWithoutAShellOrDeviceValuesOnTheCommandLine()
	{
		// Arrange. The two marked pieces do not survive in a safe name, so finding one means that a raw value was passed on.
		const string COMMAND = "$(Zq9Mark)";
		const string SECRET = "community Zq9Mark";
		const string KEY = "edge " + COMMAND + " `x`; & | > \"double\" 'single' %PATH%";
		const string LINE = "snmp-server " + SECRET + " " + COMMAND;
		ConfigArchiveEntry entry = GitStoreSandbox.Entry("hostname a\n" + LINE + "\n", key: KEY) with { Name = KEY, Actor = KEY };
		List<(string FileName, bool Shell, string Arguments, string[] List, Dictionary<string, string?> Environment)> starts = [];
		GitConfigArchiveStore store = _sandbox.CreateStore(start => starts.Add((
			start.FileName,
			start.UseShellExecute,
			start.Arguments,
			[.. start.ArgumentList],
			new Dictionary<string, string?>(start.Environment, StringComparer.Ordinal))));

		// Act
		ConfigArchiveAddResult added = await store.AddAsync(entry, Ct);
		_ = await store.AddAsync(entry with { Sha256 = new string('b', 64) }, Ct);
		_ = await store.GetLatestAsync(KEY, ConfigSource.Running, Ct);
		_ = await store.GetAsync(added.VersionId, Ct);
		_ = await store.ListAsync(KEY, ConfigSource.Running, 10, Ct);
		_ = await store.ListDevicesAsync(Ct);

		// Assert
		Assert.NotEmpty(starts);
		string home = Path.Combine(_sandbox.Root, GitConfigArchiveStore.HOME_DIRECTORY);
		foreach ((string fileName, bool shell, string arguments, string[] list, Dictionary<string, string?> environment) in starts)
		{
			Assert.Equal("git", Path.GetFileNameWithoutExtension(fileName));
			Assert.False(shell);
			Assert.Empty(arguments);
			Assert.True(
				list is ["--version"] || list.Contains("--git-dir=" + _sandbox.Repository) || (list.IndexOf("--git-dir") is >= 0 and int at && list.ElementAtOrDefault(at + 1) == _sandbox.Repository),
				"A git process does not name the repository of the store: " + string.Join(' ', list));
			foreach (string value in list.Concat(environment.Values.Select(static value => value ?? string.Empty)))
			{
				Assert.DoesNotContain(COMMAND, value, StringComparison.Ordinal);
				Assert.DoesNotContain(SECRET, value, StringComparison.Ordinal);
			}

			Assert.Equal(home, environment.GetValueOrDefault("HOME"));
			Assert.Equal(home, environment.GetValueOrDefault("XDG_CONFIG_HOME"));
			if (OperatingSystem.IsWindows())
			{
				Assert.Equal(home, environment.GetValueOrDefault("USERPROFILE"));
			}

			Assert.False(string.IsNullOrEmpty(environment.GetValueOrDefault("GIT_CONFIG_NOSYSTEM")));
			Assert.Equal("0", environment.GetValueOrDefault("GIT_TERMINAL_PROMPT"));
			Assert.True(environment.TryGetValue("GIT_CONFIG_GLOBAL", out string? global), "GIT_CONFIG_GLOBAL is not set.");
			Assert.True(
				string.IsNullOrEmpty(global) || global is "/dev/null" or "NUL" || (global.StartsWith(_sandbox.Root, StringComparison.Ordinal) && (!File.Exists(global) || new FileInfo(global).Length == 0)),
				"GIT_CONFIG_GLOBAL names a configuration that holds something: " + global);
			if (environment.TryGetValue("GIT_INDEX_FILE", out string? index))
			{
				Assert.Equal(Path.Combine(_sandbox.Root, GitConfigArchiveStore.INDEX_FILE), index);
			}
		}
	}

	// The traps are planted in the repository of the store, whose configuration git always reads. Each writes a marker file in the temporary directory and does
	// nothing else.
	[Fact]
	public async Task AddAsync_ToARepositoryWithPlantedHooksFiltersAndConfig_RunsNoneOfThem()
	{
		// Arrange
		ConfigArchiveAddResult first = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(), Ct);
		(string markers, string elsewhere) = await PlantTrapsAsync();
		ConfigArchiveEntry changed = GitStoreSandbox.Entry("hostname edge-1\r\nchanged\n", 'b');
		GitConfigArchiveStore store = _sandbox.CreateStore();

		// Act
		ConfigArchiveAddResult added = await store.AddAsync(changed, Ct);
		_ = await store.AddAsync(GitStoreSandbox.Entry(source: ConfigSource.Startup), Ct);
		ConfigArchiveVersion? latest = await store.GetLatestAsync(changed.DeviceKey, ConfigSource.Running, Ct);
		ConfigArchiveVersion? old = await store.GetAsync(first.VersionId, Ct);
		IReadOnlyList<ConfigArchiveVersion> list = await store.ListAsync(changed.DeviceKey, ConfigSource.Running, 10, Ct);
		IReadOnlyList<string> devices = await store.ListDevicesAsync(Ct);

		// Assert
		Assert.Empty(Directory.GetFiles(markers).Select(static path => Path.GetFileName(path)));
		Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere));
		Assert.Equal(changed, latest?.Entry);
		Assert.Equal(GitStoreSandbox.Entry(), old?.Entry);
		Assert.Equal([added.VersionId, first.VersionId], list.Select(static version => version.VersionId));
		Assert.Equal([changed.DeviceKey], devices);
		string file = Assert.Single(await _sandbox.FilesAsync(added.VersionId), static path => path.EndsWith("running.cfg", StringComparison.Ordinal));
		Assert.Equal(Encoding.UTF8.GetBytes(changed.Text), await TestGit.RunAsync(_sandbox.Folder, _sandbox.Repository, "cat-file", "blob", added.VersionId + ":" + file));
	}

	// The control of the test above: plain git, which guards against none of the traps, springs them. Without it a passing test could mean that no trap was
	// ever set. It runs the planted scripts on purpose, so it runs only where the owner of the machine asks for it.
	[Fact]
	public async Task PlantedTraps_RunByPlainGit_LeaveTheirMarkers()
	{
		// Arrange
		Assert.SkipUnless(
			string.Equals(Environment.GetEnvironmentVariable(HOOK_CONTROL_VARIABLE), "1", StringComparison.Ordinal),
			"Runs planted hooks and a filter with plain git. Set " + HOOK_CONTROL_VARIABLE + " to 1 to run it.");
		_ = Directory.CreateDirectory(_sandbox.Repository);
		_ = await _sandbox.GitAsync("init", "--quiet", "--bare");
		string probe = Path.Combine(_sandbox.Folder, "probe.cfg");
		await File.WriteAllTextAsync(probe, "probe\n", Ct);
		string blob = await _sandbox.GitAsync("hash-object", "-w", probe);
		(string markers, string _) = await PlantTrapsAsync();

		// Act: a reference outside refs/heads may name a blob, so no commit has to be made.
		_ = await _sandbox.GitAsync("update-ref", "refs/probe/one", blob);
		_ = await _sandbox.GitAsync("-c", "core.hooksPath=" + Path.Combine(_sandbox.Repository, "hooks"), "update-ref", "refs/probe/two", blob);
		_ = await _sandbox.GitAsync("hash-object", "-w", "--path=devices/probe/running.cfg", probe);

		// Assert
		Assert.True(File.Exists(Path.Combine(markers, "configured-reference-transaction")), "The hook of core.hooksPath does not run for plain git.");
		Assert.True(File.Exists(Path.Combine(markers, "repository-reference-transaction")), "The hook of the repository does not run for plain git.");
		Assert.True(File.Exists(Path.Combine(markers, "filter-clean")), "The filter of the attributes does not run for plain git.");
	}

	// The root may lie inside a working tree of the host. git must never go looking for that repository.
	[Fact]
	public async Task AddAsync_BelowAnotherRepository_LeavesThatRepositoryUntouched()
	{
		// Arrange
		string outer = Path.Combine(_sandbox.Folder, ".git");
		_ = await TestGit.RunAsync(_sandbox.Folder, outer, "init", "--quiet");
		SortedDictionary<string, string> before = GitStoreSandbox.Snapshot(outer);

		// Act
		ConfigArchiveAddResult added = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(), Ct);

		// Assert
		Assert.Equal(added.VersionId, await _sandbox.GitAsync("rev-parse", GitConfigArchiveStore.BRANCH));
		Assert.Equal(before, GitStoreSandbox.Snapshot(outer));
	}

	private async Task<(string Markers, string Elsewhere)> PlantTrapsAsync()
	{
		string traps = Path.Combine(_sandbox.Folder, "traps");
		string markers = Path.Combine(traps, "markers");
		string hooks = Path.Combine(traps, "hooks");
		string elsewhere = Path.Combine(_sandbox.Folder, "elsewhere");
		foreach (string directory in (string[])[markers, hooks, elsewhere, Path.Combine(_sandbox.Repository, "hooks"), Path.Combine(_sandbox.Repository, "info")])
		{
			_ = Directory.CreateDirectory(directory);
		}

		foreach (string hook in (string[])["reference-transaction", "post-index-change", "pre-auto-gc", "pre-commit", "post-commit", "post-update"])
		{
			await WriteTrapAsync(Path.Combine(_sandbox.Repository, "hooks", hook), Path.Combine(markers, "repository-" + hook));
			await WriteTrapAsync(Path.Combine(hooks, hook), Path.Combine(markers, "configured-" + hook));
		}

		string Trap(string name) => ShellPath(Path.Combine(traps, name));
		foreach (string name in (string[])["fsmonitor", "filter-smudge", "textconv", "external-diff", "gpg"])
		{
			await WriteTrapAsync(Trap(name), Path.Combine(markers, name));
		}

		// A clean filter has to give back what it is given.
		await WriteTrapAsync(Trap("filter-clean"), Path.Combine(markers, "filter-clean"), "cat\n");

		// Values with a command line are quoted for the shell that git would start them with.
		string included = Path.Combine(traps, "included.config");
		await File.WriteAllTextAsync(included, $"[core]\n\thooksPath = \"{ShellPath(hooks)}\"\n\tpager = \"'{Trap("external-diff")}'\"\n", Ct);
		await File.AppendAllTextAsync(
			Path.Combine(_sandbox.Repository, "config"),
			string.Join(
				'\n',
				"[core]",
				$"\thooksPath = \"{ShellPath(hooks)}\"",
				$"\tfsmonitor = \"'{Trap("fsmonitor")}'\"",
				$"\tworktree = \"{ShellPath(elsewhere)}\"",
				"\tbare = false",
				"\tautocrlf = true",
				"[filter \"trap\"]",
				$"\tclean = \"'{Trap("filter-clean")}'\"",
				$"\tsmudge = \"'{Trap("filter-smudge")}'\"",
				"\trequired = true",
				"[diff]",
				$"\texternal = \"'{Trap("external-diff")}'\"",
				"[diff \"trap\"]",
				$"\ttextconv = \"'{Trap("textconv")}'\"",
				"[commit]",
				"\tgpgSign = true",
				"[gpg]",
				$"\tprogram = \"{Trap("gpg")}\"",
				"[gc]",
				"\tauto = 1",
				"[include]",
				$"\tpath = \"{ShellPath(included)}\"",
				string.Empty),
			Ct);
		await File.WriteAllTextAsync(Path.Combine(_sandbox.Repository, "info", "attributes"), "* filter=trap diff=trap text eol=crlf\n", Ct);

		return (markers, elsewhere);
	}

	// git reads a backslash in a configuration value as an escape, and the shell of Git for Windows takes forward slashes.
	private static string ShellPath(string path) => path.Replace(Path.DirectorySeparatorChar, '/');

	// A script that leaves a marker file and nothing else. Line ends are LF, or the shell would not read it. Git for Windows runs it with its own sh.
	private static async Task WriteTrapAsync(string script, string marker, string then = "")
	{
		await File.WriteAllTextAsync(script, "#!/bin/sh\n: > '" + ShellPath(marker) + "'\n" + then, Ct);
		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}
}
