// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// A host that runs with variables which send <c>git</c> elsewhere, as a process started from a hook or a build of another repository does.
/// </summary>
[Collection(nameof(HostEnvironmentCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitConfigArchiveStoreEnvironmentTests
{
	private const string ELSEWHERE = "hostile-elsewhere";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task AddAsync_UnderAHostileHostEnvironment_WritesOnlyIntoTheStoreRepository()
	{
		// Arrange
		using GitStoreSandbox sandbox = new();
		string elsewhere = Path.Combine(sandbox.Folder, ELSEWHERE);
		Dictionary<string, string> hostile = await PrepareElsewhereAsync(sandbox, elsewhere);
		SortedDictionary<string, string> before = GitStoreSandbox.Snapshot(elsewhere);
		List<string> inherited = [];
		GitConfigArchiveStore store = sandbox.CreateStore(start => inherited.AddRange(
			start.Environment
				.Where(static variable => variable.Value?.Contains(ELSEWHERE, StringComparison.Ordinal) == true)
				.Select(static variable => variable.Key)
				.Where(static name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase) || name is "HOME" or "XDG_CONFIG_HOME")));
		Dictionary<string, string?> saved = hostile.Keys.ToDictionary(static name => name, static name => Environment.GetEnvironmentVariable(name), StringComparer.Ordinal);
		ConfigArchiveEntry changed = GitStoreSandbox.Entry(hash: 'b');

		// Act
		ConfigArchiveVersion? latest;
		IReadOnlyList<ConfigArchiveVersion> list;
		try
		{
			foreach ((string name, string value) in hostile)
			{
				Environment.SetEnvironmentVariable(name, value);
			}

			_ = await store.AddAsync(GitStoreSandbox.Entry(), Ct);
			_ = await store.AddAsync(changed, Ct);
			latest = await store.GetLatestAsync(changed.DeviceKey, ConfigSource.Running, Ct);
			list = await store.ListAsync(changed.DeviceKey, ConfigSource.Running, 10, Ct);
		}
		finally
		{
			foreach ((string name, string? value) in saved)
			{
				Environment.SetEnvironmentVariable(name, value);
			}
		}

		// Assert
		Assert.Empty(inherited);
		Assert.Equal(changed, latest?.Entry);
		Assert.Equal(2, list.Count);
		Assert.Equal("2", await sandbox.GitAsync("rev-list", "--count", GitConfigArchiveStore.BRANCH));
		Assert.DoesNotContain(ELSEWHERE, await sandbox.GitAsync("log", "--format=%an %ae %cn %ce", GitConfigArchiveStore.BRANCH), StringComparison.Ordinal);
		Assert.Equal(before, GitStoreSandbox.Snapshot(elsewhere));
	}

	// Another repository, and the directories and files that the variables name. The hooks of the template and of the configuration only leave a marker.
	private static async Task<Dictionary<string, string>> PrepareElsewhereAsync(GitStoreSandbox sandbox, string elsewhere)
	{
		string At(params string[] parts) => Path.Combine([elsewhere, .. parts]);
		foreach (string directory in (string[])["work", "objects", "alternates", "common", "exec", "hooks", "markers", "template", "home", "xdg"])
		{
			_ = Directory.CreateDirectory(At(directory));
		}

		_ = Directory.CreateDirectory(At("template", "hooks"));
		_ = Directory.CreateDirectory(At("xdg", "git"));
		_ = await TestGit.RunAsync(sandbox.Folder, At("bystander.git"), "init", "--quiet", "--bare");
		foreach (string hook in (string[])[At("hooks", "reference-transaction"), At("template", "hooks", "reference-transaction")])
		{
			await File.WriteAllTextAsync(hook, "#!/bin/sh\n: > '" + At("markers", "hook") + "'\n", Ct);
			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			}
		}

		string forGit(string path) => path.Replace('\\', '/');
		string config = $"[core]\n\thooksPath = \"{forGit(At("hooks"))}\"\n[init]\n\ttemplateDir = \"{forGit(At("template"))}\"\n";
		await File.WriteAllTextAsync(At("hostile.gitconfig"), config, Ct);
		await File.WriteAllTextAsync(At("home", ".gitconfig"), config, Ct);
		await File.WriteAllTextAsync(At("xdg", "git", "config"), config, Ct);

		return new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["GIT_DIR"] = At("bystander.git"),
			["GIT_WORK_TREE"] = At("work"),
			["GIT_INDEX_FILE"] = At("index"),
			["GIT_OBJECT_DIRECTORY"] = At("objects"),
			["GIT_ALTERNATE_OBJECT_DIRECTORIES"] = At("alternates"),
			["GIT_COMMON_DIR"] = At("common"),
			["GIT_NAMESPACE"] = ELSEWHERE,
			["GIT_CONFIG_PARAMETERS"] = "'core.hooksPath=" + forGit(At("hooks")) + "'",
			["GIT_CONFIG_COUNT"] = "1",
			["GIT_CONFIG_KEY_0"] = "core.hooksPath",
			["GIT_CONFIG_VALUE_0"] = forGit(At("hooks")),
			["GIT_CONFIG_GLOBAL"] = At("hostile.gitconfig"),
			["GIT_CONFIG_SYSTEM"] = At("hostile.gitconfig"),
			["GIT_TEMPLATE_DIR"] = At("template"),
			["GIT_TRACE"] = At("trace.log"),
			["GIT_TRACE2_EVENT"] = At("trace2.log"),
			["GIT_EXEC_PATH"] = At("exec"),
			["GIT_AUTHOR_NAME"] = ELSEWHERE,
			["GIT_COMMITTER_EMAIL"] = ELSEWHERE + "@example.test",
			["HOME"] = At("home"),
			["XDG_CONFIG_HOME"] = At("xdg"),
		};
	}
}
