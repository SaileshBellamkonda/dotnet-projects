// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// One temporary directory of a test of the Git store, with the root of the archive inside it. Everything a test writes is below <see cref="Folder"/>,
/// which is removed when the sandbox is disposed.
/// </summary>
internal sealed class GitStoreSandbox : IDisposable
{
	/// <summary>The home of the <c>git</c> that the tests themselves run.</summary>
	public const string TEST_HOME = "test-home";

	/// <summary>The name of the root: unlike any word of an error message, and with a space, which shows that no path is put on a command line unquoted.</summary>
	public const string ROOT_NAME = "zq9 root";

	public GitStoreSandbox()
	{
		TestGit.Require();
		Folder = Directory.CreateTempSubdirectory("nettiller-config-archive-").FullName;
	}

	/// <summary>Gets the temporary directory.</summary>
	public string Folder { get; }

	/// <summary>Gets the root of the archive. It does not exist until a store creates it.</summary>
	public string Root => Path.Combine(Folder, ROOT_NAME);

	/// <summary>Gets the bare repository of the store.</summary>
	public string Repository => Path.Combine(Root, GitConfigArchiveStore.REPOSITORY_DIRECTORY);

	/// <summary>Gets the logger of every store that this sandbox makes.</summary>
	public RecordingLogger<GitConfigArchiveStore> Logger { get; } = new();

	/// <summary>Makes an entry. Entries of one hash character and one text have the same content.</summary>
	public static ConfigArchiveEntry Entry(string text = "hostname edge-1\n", char hash = 'a', string key = "cmdb-100", ConfigSource source = ConfigSource.Running) => new()
	{
		DeviceKey = key,
		Name = "edge-1",
		Source = source,
		DeviceType = "cisco_ios",
		Text = text,
		Sha256 = new string(hash, 64),
		CapturedAt = new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero),
		Actor = "netops",
	};

	/// <summary>Makes a store over <see cref="Root"/>, as a process that starts does.</summary>
	/// <param name="starting">Watches or changes each process before it starts.</param>
	/// <param name="timeout">How long one process may run; a minute when <see langword="null"/>.</param>
	/// <param name="maxTextChars">The cap of an entry; the default of the options when <see langword="null"/>.</param>
	/// <returns>The store.</returns>
	public GitConfigArchiveStore CreateStore(Action<ProcessStartInfo>? starting = null, TimeSpan? timeout = null, int? maxTextChars = null)
	{
		ConfigArchiveOptions options = new();
		if (maxTextChars is { } cap)
		{
			options.MaxTextChars = cap;
		}

		return new GitConfigArchiveStore(Root, options, Logger) { GitStarting = starting, CommandTimeout = timeout ?? TimeSpan.FromMinutes(1) };
	}

	/// <summary>Reads the repository of the store with the <c>git</c> of the tests.</summary>
	public Task<string> GitAsync(params string[] arguments) => TestGit.TextAsync(Folder, Repository, arguments);

	/// <summary>Gives the path in a version of each file of a device, or of every device.</summary>
	public async Task<string[]> FilesAsync(string versionId) =>
		(await GitAsync("ls-tree", "-r", "--name-only", versionId)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

	/// <summary>Records every file and directory below <paramref name="directory"/>, each file with the hash of its content.</summary>
	public static SortedDictionary<string, string> Snapshot(string directory)
	{
		SortedDictionary<string, string> content = new(StringComparer.Ordinal);
		foreach (string path in Directory.EnumerateFileSystemEntries(directory, "*", Everything()))
		{
			content[Path.GetRelativePath(directory, path)] = Directory.Exists(path) ? string.Empty : Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
		}

		return content;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		// Git makes its object files read only, which Windows refuses to delete.
		foreach (string file in Directory.EnumerateFiles(Folder, "*", Everything()))
		{
			File.SetAttributes(file, FileAttributes.Normal);
		}

		Directory.Delete(Folder, recursive: true);
	}

	// Hidden files too, which on Unix are those whose name starts with a dot.
	private static EnumerationOptions Everything() => new() { RecurseSubdirectories = true, AttributesToSkip = 0 };
}
