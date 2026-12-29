// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Tests of what the Git store puts on disk, read back with the <c>git</c> of the tests. The other parts of this class cover hostile device keys and ids,
/// hostile surroundings of the <c>git</c> process and writes that do not finish.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class GitConfigArchiveStoreTests : IDisposable
{
	private readonly GitStoreSandbox _sandbox = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => _sandbox.Dispose();

	[Fact]
	public async Task AddAsync_OfEntries_WritesABareRepositoryWithTheDocumentedLayout()
	{
		// Arrange
		GitConfigArchiveStore store = _sandbox.CreateStore();

		// Act
		_ = await store.AddAsync(GitStoreSandbox.Entry(), Ct);
		_ = await store.AddAsync(GitStoreSandbox.Entry(source: ConfigSource.Startup), Ct);
		ConfigArchiveAddResult last = await store.AddAsync(GitStoreSandbox.Entry(key: "cmdb-200"), Ct);

		// Assert
		Assert.Equal("true", await _sandbox.GitAsync("rev-parse", "--is-bare-repository"));
		Assert.Equal(GitConfigArchiveStore.BRANCH, await _sandbox.GitAsync("symbolic-ref", "HEAD"));
		Assert.Empty(await _sandbox.GitAsync("remote"));
		Assert.Matches("^[0-9a-f]{40}$", last.VersionId);
		Assert.Equal(last.VersionId, await _sandbox.GitAsync("rev-parse", GitConfigArchiveStore.BRANCH));
		Assert.Equal("3", await _sandbox.GitAsync("rev-list", "--count", GitConfigArchiveStore.BRANCH));
		Assert.Empty(await _sandbox.GitAsync("rev-list", "--merges", GitConfigArchiveStore.BRANCH));

		string[] files = await _sandbox.FilesAsync(last.VersionId);
		IGrouping<string, string>[] devices = [.. files.GroupBy(static file => file[..file.LastIndexOf('/')], StringComparer.Ordinal)];
		Assert.Equal(2, devices.Length);
		Assert.All(devices, static device => Assert.StartsWith("devices/", device.Key, StringComparison.Ordinal));
		Assert.Equal(
			["running.cfg", "running.json", "running.cfg", "running.json", "startup.cfg", "startup.json"],
			devices.OrderBy(static device => device.Count()).SelectMany(static device => device.Select(static file => file[(file.LastIndexOf('/') + 1)..]).Order(StringComparer.Ordinal)));

		Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(_sandbox.Root, GitConfigArchiveStore.HOME_DIRECTORY)));
		Assert.Empty(Directory.EnumerateFileSystemEntries(_sandbox.Root)
			.Select(static path => Path.GetFileName(path))
			.Except([GitConfigArchiveStore.REPOSITORY_DIRECTORY, GitConfigArchiveStore.HOME_DIRECTORY, GitConfigArchiveStore.LOCK_FILE, GitConfigArchiveStore.INDEX_FILE], StringComparer.Ordinal));
	}

	// A store keeps the entry as it is given: no line end conversion, no encoding mark added or taken away.
	[Fact]
	public async Task AddAsync_OfATextWithMixedLineEndsAndAByteOrderMark_StoresItsExactBytes()
	{
		// Arrange
		const string TEXT = "\uFEFFhostname edge-1\r\n!\n  trailing space \r\nbanner \u00fc \U0001F600\r\0\nno line end at the end";
		GitConfigArchiveStore store = _sandbox.CreateStore();

		// Act
		ConfigArchiveAddResult added = await store.AddAsync(GitStoreSandbox.Entry(TEXT), Ct);
		ConfigArchiveVersion? version = await store.GetAsync(added.VersionId, Ct);

		// Assert
		string file = Assert.Single(await _sandbox.FilesAsync(added.VersionId), static path => path.EndsWith(".cfg", StringComparison.Ordinal));
		Assert.Equal(Encoding.UTF8.GetBytes(TEXT), await TestGit.RunAsync(_sandbox.Folder, _sandbox.Repository, "cat-file", "blob", added.VersionId + ":" + file));
		Assert.Equal(TEXT, version?.Entry.Text, StringComparer.Ordinal);
	}

	[Fact]
	public async Task AddAsync_OfAnEntry_WritesItsOtherMembersAsJsonBesideTheText()
	{
		// Arrange
		ConfigArchiveEntry entry = GitStoreSandbox.Entry();
		GitConfigArchiveStore store = _sandbox.CreateStore();

		// Act
		ConfigArchiveAddResult added = await store.AddAsync(entry, Ct);

		// Assert
		string file = Assert.Single(await _sandbox.FilesAsync(added.VersionId), static path => path.EndsWith(".json", StringComparison.Ordinal));
		string json = await _sandbox.GitAsync("cat-file", "blob", added.VersionId + ":" + file);
		using JsonDocument document = JsonDocument.Parse(json);
		Assert.Equal(entry.DeviceKey, document.RootElement.GetProperty("deviceKey").GetString());
		Assert.Equal(entry.Sha256, document.RootElement.GetProperty("sha256").GetString());
		Assert.DoesNotContain("hostname", json, StringComparison.Ordinal);
	}

	// Neither the actor nor anything of the device becomes the author or the committer.
	[Fact]
	public async Task AddAsync_WhateverTheActor_CommitsUnderOneFixedIdentity()
	{
		// Arrange
		GitConfigArchiveStore store = _sandbox.CreateStore();

		// Act
		_ = await store.AddAsync(GitStoreSandbox.Entry() with { Actor = "alice <alice@example.test>" }, Ct);
		_ = await store.AddAsync(GitStoreSandbox.Entry(hash: 'b', key: "cmdb-200") with { Actor = "bob\ncommitter mallory" }, Ct);

		// Assert
		string[] identities = (await _sandbox.GitAsync("log", "--format=%an|%ae|%cn|%ce", GitConfigArchiveStore.BRANCH)).Split('\n');
		Assert.Equal(2, identities.Length);
		string identity = Assert.Single(identities.Distinct(StringComparer.Ordinal));
		foreach (string value in (string[])["alice", "bob", "mallory", "cmdb-", "edge-1"])
		{
			Assert.DoesNotContain(value, identity, StringComparison.OrdinalIgnoreCase);
		}
	}

	[Fact]
	public async Task GetAsync_ByANewStoreOverTheSameRoot_ReadsWhatWasAdded()
	{
		// Arrange
		ConfigArchiveEntry entry = GitStoreSandbox.Entry();
		ConfigArchiveAddResult added = await _sandbox.CreateStore().AddAsync(entry, Ct);

		// Act
		GitConfigArchiveStore restarted = _sandbox.CreateStore();
		ConfigArchiveVersion? version = await restarted.GetAsync(added.VersionId, Ct);

		// Assert
		Assert.Equal(entry, version?.Entry);
		Assert.Equal([entry.DeviceKey], await restarted.ListDevicesAsync(Ct));
	}

	// The largest entry of the default options goes in and comes out, so no pipe of the process fills up and stops it.
	[Fact]
	public async Task AddAsync_OfATextOfTheDefaultCap_ReadsItBack()
	{
		// Arrange
		ConfigArchiveEntry entry = GitStoreSandbox.Entry(new string('x', 4 * 1024 * 1024));
		GitConfigArchiveStore store = _sandbox.CreateStore();

		// Act
		ConfigArchiveAddResult added = await store.AddAsync(entry, Ct);
		ConfigArchiveVersion? version = await store.GetAsync(added.VersionId, Ct);

		// Assert
		Assert.Equal(entry.Text, version?.Entry.Text, StringComparer.Ordinal);
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task AddAsync_ToAMissingRoot_CreatesItForTheOwnerAlone()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "File modes are a Unix feature.");

		// Act
		_ = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(), Ct);

		// Assert
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(_sandbox.Root));
		Assert.DoesNotContain(ArchiveLogBlock.BROAD_ROOT, _sandbox.Logger.EventIds);
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task AddAsync_ToARootThatOthersCanRead_LogsOneWarningWithoutThePath()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "File modes are a Unix feature.");
		_ = Directory.CreateDirectory(_sandbox.Root);
		File.SetUnixFileMode(
			_sandbox.Root,
			UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
		GitConfigArchiveStore store = _sandbox.CreateStore();

		// Act
		_ = await store.AddAsync(GitStoreSandbox.Entry(), Ct);
		_ = await store.AddAsync(GitStoreSandbox.Entry(hash: 'b'), Ct);

		// Assert
		Assert.Equal([ArchiveLogBlock.BROAD_ROOT], _sandbox.Logger.EventIds);
		Assert.Equal(["ArchiveRootNotPrivate"], _sandbox.Logger.EventNames);
		(LogLevel level, string message) = Assert.Single(_sandbox.Logger.Messages);
		Assert.Equal(LogLevel.Warning, level);
		Assert.DoesNotContain(GitStoreSandbox.ROOT_NAME, message, StringComparison.Ordinal);
	}
}
