// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Management.Archive;

// Device keys, sources and version ids that try to leave the archive, to become an option or a revision, or to share the history of another device.
public sealed partial class GitConfigArchiveStoreTests
{
	private const int MAX_DEVICE_DIRECTORY = 100;

	private const string CANARY = "canary";

	private static readonly string[] _hostileKeys =
	[
		".",
		"..",
		"../../outside",
		"a/../../b",
		"..\\..\\outside",
		"/etc/passwd",
		"C:\\Windows\\system.ini",
		"\\\\server\\share",
		"devices/other",
		"-rf",
		"--upload-pack=touch",
		"--",
		".git",
		".GIT",
		"git~1",
		".g\u200cit",
		".gitattributes",
		".gitmodules",
		"CON",
		"nul.lab.example",
		"COM1",
		"trailing dot.",
		"trailing space ",
		"two\nlines",
		"nul\0byte",
		"tab\there",
		"$(touch PWNED) `id` ; | & > \"double\" 'single' %PATH%",
		"HEAD:devices",
		"*",
		"Router1",
		"router1",
		"ROUTER1",
		"\u00fc",
		"\u00dc",
		"u\u0308",
		new string('k', 4000),
		new string('k', 3999) + "K",
	];

	// What the hex tail keeps apart and the rest of the name cannot hide: no separator, no leading dot or dash.
	private const string DEVICE_DIRECTORY = "^[A-Za-z0-9_][A-Za-z0-9._-]*-[0-9a-f]{32,}$";

	public static TheoryData<int> HostileKeys => [.. Enumerable.Range(0, _hostileKeys.Length)];

	[GeneratedRegex("^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\\..*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
	private static partial Regex WindowsDeviceName();

	[Theory]
	[MemberData(nameof(HostileKeys))]
	public async Task AddAsync_OfAHostileDeviceKey_KeepsItsFilesBelowTheRoot(int index)
	{
		// Arrange
		string key = _hostileKeys[index];
		ConfigArchiveEntry entry = GitStoreSandbox.Entry(key: key) with { Name = key };
		await File.WriteAllTextAsync(Path.Combine(_sandbox.Folder, CANARY), "untouched", Ct);
		GitConfigArchiveStore store = _sandbox.CreateStore();

		// Act
		ConfigArchiveAddResult added = await store.AddAsync(entry, Ct);
		ConfigArchiveVersion? latest = await store.GetLatestAsync(key, ConfigSource.Running, Ct);

		// Assert
		Assert.Equal(entry, latest?.Entry);
		Assert.Equal([key], await store.ListDevicesAsync(Ct));

		string[] files = await _sandbox.FilesAsync(added.VersionId);
		Assert.Equal(2, files.Length);
		string directory = Assert.Single(files.Select(static file => file.Split('/')).Select(static parts =>
		{
			Assert.Equal(3, parts.Length);
			Assert.Equal("devices", parts[0]);
			return parts[1];
		}).Distinct(StringComparer.Ordinal));
		AssertSafeDirectoryName(directory);
		Assert.Equal(["running.cfg", "running.json"], files.Select(static file => file[(file.LastIndexOf('/') + 1)..]).Order(StringComparer.Ordinal));

		Assert.Equal("untouched", await File.ReadAllTextAsync(Path.Combine(_sandbox.Folder, CANARY), Ct));
		Assert.Empty(Directory.EnumerateFileSystemEntries(_sandbox.Folder)
			.Select(static path => Path.GetFileName(path))
			.Except([CANARY, GitStoreSandbox.ROOT_NAME, GitStoreSandbox.TEST_HOME], StringComparer.Ordinal));
		Assert.Empty(Directory.EnumerateFileSystemEntries(_sandbox.Folder, "PWNED", SearchOption.AllDirectories));
	}

	// Keys that differ only in case, in their normal form or after the point where a name is cut are different devices, on any file system a clone lands on.
	[Fact]
	public async Task AddAsync_OfAllHostileKeys_KeepsASeparateHistoryForEach()
	{
		// Arrange
		GitConfigArchiveStore store = _sandbox.CreateStore();

		// Act
		string last = string.Empty;
		for (int i = 0; i < _hostileKeys.Length; i++)
		{
			ConfigArchiveAddResult added = await store.AddAsync(GitStoreSandbox.Entry("key " + i.ToString(CultureInfo.InvariantCulture), key: _hostileKeys[i]), Ct);
			Assert.Equal(ConfigArchiveAddStatus.Added, added.Status);
			last = added.VersionId;
		}

		// Assert
		Assert.Equal(_hostileKeys.Order(StringComparer.Ordinal), await store.ListDevicesAsync(Ct));
		string[] directories = [.. (await _sandbox.FilesAsync(last)).Select(static file => file.Split('/')[1]).Distinct(StringComparer.Ordinal)];
		Assert.Equal(_hostileKeys.Length, directories.Distinct(StringComparer.OrdinalIgnoreCase).Count());
		for (int i = 0; i < _hostileKeys.Length; i++)
		{
			ConfigArchiveVersion version = Assert.Single(await store.ListAsync(_hostileKeys[i], ConfigSource.Running, int.MaxValue, Ct));
			Assert.Equal("key " + i.ToString(CultureInfo.InvariantCulture), version.Entry.Text);
		}
	}

	// UTF-8 has no form for half of a surrogate pair, so a store that encodes such keys without care gives two of them one history.
	[Fact]
	public async Task AddAsync_OfKeysThatDifferInUnpairedSurrogates_NeverMergesTheirHistories()
	{
		// Arrange
		string[] keys = ["edge-\ud800", "edge-\udfff", "edge-\ufffd"];
		GitConfigArchiveStore store = _sandbox.CreateStore();

		// Act: a store may refuse a key that it cannot keep as it is.
		List<string> accepted = [];
		foreach (string key in keys)
		{
			try
			{
				_ = await store.AddAsync(GitStoreSandbox.Entry(key: key), Ct);
				accepted.Add(key);
			}
			catch (ArgumentException)
			{
			}
		}

		// Assert
		Assert.Contains("edge-\ufffd", accepted);
		Assert.Equal(accepted.Order(StringComparer.Ordinal), await store.ListDevicesAsync(Ct));
		foreach (string key in accepted)
		{
			ConfigArchiveVersion version = Assert.Single(await store.ListAsync(key, ConfigSource.Running, int.MaxValue, Ct));
			Assert.Equal(key, version.Entry.DeviceKey, StringComparer.Ordinal);
		}
	}

	// "{id}" stands for a real version id and "{39}" for its first 39 characters. All of these mean something to git or to a careless check.
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("HEAD")]
	[InlineData("main")]
	[InlineData("refs/heads/main")]
	[InlineData("--output=stolen")]
	[InlineData("-p")]
	[InlineData("{id}^")]
	[InlineData("{id}~1")]
	[InlineData("{id}^{tree}")]
	[InlineData("{id}:devices")]
	[InlineData("{id}\n")]
	[InlineData("{id}\0")]
	[InlineData(" {id}")]
	[InlineData("{id}0")]
	[InlineData("{39}")]
	[InlineData("abc")]
	[InlineData("\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41\uff41")]
	public async Task GetAsync_OfAnIdThatIsNotAHexCommitId_IsRefusedBeforeGitRuns(string form)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(form);
		int started = 0;
		GitConfigArchiveStore store = _sandbox.CreateStore(_ => started++);
		ConfigArchiveAddResult added = await store.AddAsync(GitStoreSandbox.Entry(), Ct);
		string id = form
			.Replace("{id}", added.VersionId, StringComparison.Ordinal)
			.Replace("{39}", added.VersionId[..39], StringComparison.Ordinal);
		int before = started;

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(() => store.GetAsync(id, Ct));
		Assert.Equal(before, started);
	}

	// The id of a file or of a tree has the right form and names no version.
	[Fact]
	public async Task GetAsync_OfTheIdOfAnObjectThatIsNotACommit_GivesNothing()
	{
		// Arrange
		GitConfigArchiveStore store = _sandbox.CreateStore();
		ConfigArchiveAddResult added = await store.AddAsync(GitStoreSandbox.Entry(), Ct);
		string tree = await _sandbox.GitAsync("rev-parse", added.VersionId + "^{tree}");
		string file = (await _sandbox.FilesAsync(added.VersionId))[0];
		string blob = await _sandbox.GitAsync("rev-parse", added.VersionId + ":" + file);

		// Act and Assert
		Assert.Null(await store.GetAsync(tree, Ct));
		Assert.Null(await store.GetAsync(blob, Ct));
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public async Task Store_OfABlankDeviceKey_IsRefusedBeforeGitRuns(string key)
	{
		// Arrange
		int started = 0;
		GitConfigArchiveStore store = _sandbox.CreateStore(_ => started++);

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(() => store.AddAsync(GitStoreSandbox.Entry(key: key), Ct));
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(() => store.GetLatestAsync(key, ConfigSource.Running, Ct));
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(() => store.ListAsync(key, ConfigSource.Running, 1, Ct));
		Assert.Equal(0, started);
	}

	// The source names a file, so a value that the enumeration does not define is refused like a bad key.
	[Fact]
	public async Task Store_OfAnUndefinedSource_IsRefusedBeforeGitRuns()
	{
		// Arrange
		const ConfigSource UNDEFINED = (ConfigSource)99;
		int started = 0;
		GitConfigArchiveStore store = _sandbox.CreateStore(_ => started++);

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(() => store.AddAsync(GitStoreSandbox.Entry(source: UNDEFINED), Ct));
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(() => store.GetLatestAsync("cmdb-100", UNDEFINED, Ct));
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(() => store.ListAsync("cmdb-100", UNDEFINED, 1, Ct));
		Assert.Equal(0, started);
	}

	[Fact]
	public async Task AddAsync_OfATextLongerThanTheCap_IsRefusedBeforeGitRuns()
	{
		// Arrange
		int started = 0;
		GitConfigArchiveStore store = _sandbox.CreateStore(_ => started++, maxTextChars: 256);

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(() => store.AddAsync(GitStoreSandbox.Entry(new string('a', 257)), Ct));
		Assert.Equal(0, started);
	}

	private static void AssertSafeDirectoryName(string directory)
	{
		Assert.Matches(DEVICE_DIRECTORY, directory);
		Assert.True(directory.Length <= MAX_DEVICE_DIRECTORY, "The directory of a device is longer than a file system or a clone on Windows takes.");
		Assert.DoesNotMatch(WindowsDeviceName(), directory);
	}
}
