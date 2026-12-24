// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Text;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Keeps the versions of device configurations as commits of a bare Git repository below a directory.
/// </summary>
/// <remarks>
/// <para>
/// <b>Layout.</b> Below the root are the bare repository <c>repository.git</c>, the empty directory <c>home</c> that <c>git</c> is given as its home, the file
/// <c>store.lock</c> that one writer holds at a time and the private index <c>index</c>. Each version is a commit of <c>refs/heads/main</c>, and its id is the
/// commit id. A commit holds <c>devices/&lt;device&gt;/&lt;source&gt;.cfg</c> with the text as UTF-8 without any change, and a <c>.json</c> file beside it
/// with the other members of the entry. <c>&lt;device&gt;</c> is a name of at most 100 characters that is made from the device key and ends in a hash of it,
/// so no device key or name can be read as a path or an option.
/// </para>
/// <para>
/// <b>The <c>git</c> process.</b> Git 2.28 or later is needed, found on the <c>PATH</c>. It is started without a shell, always names the repository itself,
/// inherits no variable that starts with <c>GIT_</c>, reads no configuration of the user or the system and runs no hook or filter. Each process has a time
/// limit of one minute, after which it is ended and the call fails with a <see cref="TimeoutException"/>.
/// </para>
/// <para>
/// <b>Recovery.</b> A process that is killed during a write can leave lock files behind. The next writer removes them while it holds <c>store.lock</c>, so
/// no person has to. The repository belongs to the store alone: the store puts its own <c>config</c> back over any other one. Every call refuses, with an
/// <see cref="InvalidDataException"/>, a repository that is a link or whose <c>objects</c>, <c>refs</c> or <c>refs/heads</c> is one.
/// </para>
/// <para>
/// The root is made readable by its owner alone, and a broader one that already exists is logged. There is no remote, push or credential.
/// </para>
/// <para>
/// A device key or another member that holds half of a surrogate pair has no UTF-8 form and is refused with an <see cref="ArgumentException"/>.
/// </para>
/// </remarks>
public sealed partial class GitConfigArchiveStore : IConfigArchiveStore
{
	/// <summary>The directory of the bare repository, below the root.</summary>
	internal const string REPOSITORY_DIRECTORY = "repository.git";

	/// <summary>The empty directory that <c>git</c> is given as its home, below the root.</summary>
	internal const string HOME_DIRECTORY = "home";

	/// <summary>The file that one writer holds open without sharing, below the root.</summary>
	internal const string LOCK_FILE = "store.lock";

	/// <summary>The private index of a write, below the root.</summary>
	internal const string INDEX_FILE = "index";

	/// <summary>The branch that holds the versions.</summary>
	internal const string BRANCH = "refs/heads/main";

	private const int COMMIT_ID_LENGTH = 40;

	// The versions that one process reads, which bounds what is buffered at once.
	private const int READ_BATCH = 32;

	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Initializes a new instance of the <see cref="GitConfigArchiveStore"/> class.</summary>
	/// <param name="rootDirectory">The directory of the archive. The first add creates it when it is missing.</param>
	/// <param name="options">The archive options.</param>
	/// <param name="logger">The logger.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="rootDirectory"/> is blank.</exception>
	public GitConfigArchiveStore(string rootDirectory, ConfigArchiveOptions options, ILogger<GitConfigArchiveStore> logger)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(logger);

		RootDirectory = Path.GetFullPath(rootDirectory);
		MaxTextChars = options.MaxTextChars;
		Logger = logger;
	}

	/// <summary>Gets the full path of the root.</summary>
	internal string RootDirectory { get; }

	/// <summary>Gets the largest text that the store takes.</summary>
	internal int MaxTextChars { get; }

	/// <summary>Gets the logger.</summary>
	internal ILogger<GitConfigArchiveStore> Logger { get; }

	/// <summary>Gets what is called with the start information of every process, when it is complete and just before the process starts.</summary>
	/// <remarks>For tests, which watch or change what is started. What it throws ends the call of the store, and nothing more is started for that call.</remarks>
	internal Action<ProcessStartInfo>? GitStarting { get; init; }

	/// <summary>Gets how long one process may run.</summary>
	internal TimeSpan CommandTimeout { get; init; } = TimeSpan.FromMinutes(1);

	private string Repository => Path.Combine(RootDirectory, REPOSITORY_DIRECTORY);

	/// <inheritdoc/>
	public Task<ConfigArchiveAddResult> AddAsync(ConfigArchiveEntry entry, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(entry);
		CheckHistory(entry.DeviceKey, entry.Source);
		if (entry.Text.Length > MaxTextChars)
		{
			throw new ArgumentException("The text is longer than ConfigArchiveOptions.MaxTextChars.", nameof(entry));
		}

		foreach (string? member in (ReadOnlySpan<string?>)[entry.Text, entry.Name, entry.DeviceType, entry.Sha256, entry.Actor])
		{
			CheckEncodable(member, nameof(entry));
		}

		return GuardAsync(() => WriteAsync(entry, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<ConfigArchiveVersion?> GetLatestAsync(string deviceKey, ConfigSource source, CancellationToken cancellationToken = default)
	{
		CheckHistory(deviceKey, source);
		return GuardAsync(
			async () =>
			{
				IReadOnlyList<ConfigArchiveVersion> latest = await ReadHistoryAsync(deviceKey, source, 1, cancellationToken).ConfigureAwait(false);
				return latest.Count > 0 ? latest[0] : null;
			},
			cancellationToken);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">Thrown when <paramref name="versionId"/> is not 40 lower case hexadecimal digits.</exception>
	public Task<ConfigArchiveVersion?> GetAsync(string versionId, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(versionId);
		return versionId.Length == COMMIT_ID_LENGTH && versionId.All(char.IsAsciiHexDigitLower)
			? GuardAsync(() => ReadVersionAsync(versionId, cancellationToken), cancellationToken)
			: throw new ArgumentException("The version id is not a commit id of 40 lower case hexadecimal digits.", nameof(versionId));
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<ConfigArchiveVersion>> ListAsync(string deviceKey, ConfigSource source, int max, CancellationToken cancellationToken = default)
	{
		CheckHistory(deviceKey, source);
		ArgumentOutOfRangeException.ThrowIfLessThan(max, 1);
		return GuardAsync(() => ReadHistoryAsync(deviceKey, source, max, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> ListDevicesAsync(CancellationToken cancellationToken = default) =>
		GuardAsync(() => ReadDevicesAsync(cancellationToken), cancellationToken);

	private static void CheckHistory(string deviceKey, ConfigSource source)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceKey);
		CheckEncodable(deviceKey, nameof(deviceKey));
		if (!Enum.IsDefined(source))
		{
			throw new ArgumentException("The configuration source is not one that ConfigSource defines.", nameof(source));
		}
	}

	// Half of a surrogate pair would be stored as a replacement character, which changes the entry and merges device keys.
	private static void CheckEncodable(string? value, string parameter)
	{
		try
		{
			_ = _strictUtf8.GetByteCount(value ?? string.Empty);
		}
		catch (EncoderFallbackException)
		{
			throw new ArgumentException("A member holds half of a surrogate pair, which has no UTF-8 form.", parameter);
		}
	}

	// The messages of file system failures name paths, so none of them leaves the store.
	private static async Task<T> GuardAsync<T>(Func<Task<T>> call, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		try
		{
			return await call().ConfigureAwait(false);
		}
		catch (InvalidDataException)
		{
			throw;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new IOException("The configuration archive could not read or write its directory.");
		}
	}

	private GitProcess CreateGit() => new()
	{
		Repository = Repository,
		Home = Path.Combine(RootDirectory, HOME_DIRECTORY),
		Index = Path.Combine(RootDirectory, INDEX_FILE),
		Starting = GitStarting,
		Timeout = CommandTimeout,
	};

	// Whether there is anything to read. A repository that is missing, or that a killed "git init" left without a branch, holds no version.
	private bool OpenForReading()
	{
		RefuseLinks();
		string repository = Repository;
		if (!File.Exists(Path.Combine(repository, "HEAD"))
			&& !File.Exists(Path.Combine(repository, BRANCH))
			&& !File.Exists(Path.Combine(repository, "packed-refs")))
		{
			return false;
		}

		OwnRepository();
		return true;
	}

	// The commit of the branch, or null when it has none. A broken branch is only a warning to git, which must not read as an empty archive.
	private static async Task<string?> ReadHeadAsync(GitProcess git, CancellationToken cancellationToken)
	{
		GitOutput head = await git.RunAsync(["for-each-ref", "--format=%(objectname)", BRANCH], cancellationToken: cancellationToken).ConfigureAwait(false);
		return head.WroteError ? throw GitArchiveFiles.Damaged() : head.Text.Length > 0 ? head.Text : null;
	}

	private static async Task<string[]> ReadCommitsAsync(GitProcess git, string head, string directory, ConfigSource source, int max, CancellationToken cancellationToken)
	{
		GitOutput commits = await git.RunAsync(
			[
				"rev-list",
				"--max-count=" + max.ToString(CultureInfo.InvariantCulture),
				head,
				"--",
				GitArchiveFiles.TextPath(directory, source),
				GitArchiveFiles.MetadataPath(directory, source),
			],
			cancellationToken: cancellationToken).ConfigureAwait(false);
		return commits.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
	}

	// The content of each object, in the order of the names. A name is "<commit>:<path>".
	private static async Task<List<byte[]>> ReadBlobsAsync(GitProcess git, string[] names, CancellationToken cancellationToken)
	{
		byte[] request = Encoding.ASCII.GetBytes(string.Concat(names.Select(static name => name + "\n")));
		byte[] output = (await git.RunAsync(["cat-file", "--batch"], request, cancellationToken: cancellationToken).ConfigureAwait(false)).Bytes;

		// Each answer is "<id> blob <size>", a line end, the content and a line end.
		List<byte[]> blobs = new(names.Length);
		int at = 0;
		while (blobs.Count < names.Length)
		{
			int length = output.AsSpan(at).IndexOf((byte)'\n');
			string[] header = length < 0 ? [] : Encoding.ASCII.GetString(output, at, length).Split(' ');
			if (header is not [_, "blob", string size] || !int.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out int count)
				|| count >= output.Length - at - length - 1)
			{
				throw GitArchiveFiles.Damaged();
			}

			at += length + 1;
			blobs.Add(output.AsSpan(at, count).ToArray());
			at += count + 1;
		}

		return blobs;
	}

	private static async Task<List<ConfigArchiveVersion>> ReadEntriesAsync(GitProcess git, string[] commits, string directory, ConfigSource source, CancellationToken cancellationToken)
	{
		List<ConfigArchiveVersion> versions = new(commits.Length);
		foreach (string[] batch in commits.Chunk(READ_BATCH))
		{
			string[] names =
			[
				.. batch.SelectMany(commit => (string[])[commit + ":" + GitArchiveFiles.MetadataPath(directory, source), commit + ":" + GitArchiveFiles.TextPath(directory, source)]),
			];
			List<byte[]> blobs = await ReadBlobsAsync(git, names, cancellationToken).ConfigureAwait(false);
			for (int i = 0; i < batch.Length; i++)
			{
				GitArchiveMetadata metadata = GitArchiveFiles.ReadMetadata(blobs[2 * i]);
				versions.Add(new ConfigArchiveVersion
				{
					VersionId = batch[i],
					Entry = new ConfigArchiveEntry
					{
						DeviceKey = metadata.DeviceKey,
						Name = metadata.Name,
						Source = metadata.Source,
						DeviceType = metadata.DeviceType,
						Text = Encoding.UTF8.GetString(blobs[(2 * i) + 1]),
						Sha256 = metadata.Sha256,
						IsKeyedHash = metadata.IsKeyedHash,
						CapturedAt = metadata.CapturedAt,
						Actor = metadata.Actor,
					},
				});
			}
		}

		return versions;
	}

	private async Task<IReadOnlyList<ConfigArchiveVersion>> ReadHistoryAsync(string deviceKey, ConfigSource source, int max, CancellationToken cancellationToken)
	{
		if (!OpenForReading())
		{
			return [];
		}

		GitProcess git = CreateGit();
		if (await ReadHeadAsync(git, cancellationToken).ConfigureAwait(false) is not { } head)
		{
			return [];
		}

		string directory = GitArchiveFiles.DeviceDirectory(deviceKey);
		string[] commits = await ReadCommitsAsync(git, head, directory, source, max, cancellationToken).ConfigureAwait(false);
		return await ReadEntriesAsync(git, commits, directory, source, cancellationToken).ConfigureAwait(false);
	}

	private async Task<ConfigArchiveVersion?> ReadVersionAsync(string versionId, CancellationToken cancellationToken)
	{
		if (!OpenForReading())
		{
			return null;
		}

		GitProcess git = CreateGit();
		if (await ReadHeadAsync(git, cancellationToken).ConfigureAwait(false) is not { } head)
		{
			return null;
		}

		// An unknown id is an answer here and no failure.
		GitOutput type = await git.RunAsync(["cat-file", "--batch-check=%(objecttype)"], Encoding.ASCII.GetBytes(versionId + "\n"), cancellationToken: cancellationToken)
			.ConfigureAwait(false);
		if (type.Text != "commit")
		{
			return null;
		}

		// A commit that a killed write never put on the branch is no version.
		GitOutput ancestor = await git.RunAsync(["merge-base", "--is-ancestor", versionId, head], alsoAccept: 1, cancellationToken: cancellationToken).ConfigureAwait(false);
		if (ancestor.ExitCode != 0)
		{
			return null;
		}

		// The paths that the commit changed name its history.
		GitOutput changed = await git.RunAsync(["diff-tree", "-r", "--root", "--no-commit-id", "--name-only", versionId], cancellationToken: cancellationToken)
			.ConfigureAwait(false);
		string[] path = changed.Text.Split('\n')[0].Split('/');
		if (path is not [GitArchiveFiles.DEVICES, string directory, string file])
		{
			throw GitArchiveFiles.Damaged();
		}

		ConfigSource source = file.StartsWith("startup.", StringComparison.Ordinal) ? ConfigSource.Startup : ConfigSource.Running;
		return (await ReadEntriesAsync(git, [versionId], directory, source, cancellationToken).ConfigureAwait(false))[0];
	}

	private async Task<IReadOnlyList<string>> ReadDevicesAsync(CancellationToken cancellationToken)
	{
		if (!OpenForReading())
		{
			return [];
		}

		GitProcess git = CreateGit();
		if (await ReadHeadAsync(git, cancellationToken).ConfigureAwait(false) is not { } head)
		{
			return [];
		}

		GitOutput tree = await git.RunAsync(["ls-tree", "-r", "-z", "--name-only", head, "--", GitArchiveFiles.DEVICES], cancellationToken: cancellationToken)
			.ConfigureAwait(false);

		// One metadata file of each device holds its key.
		string[] names =
		[
			.. tree.Text.Split('\0', StringSplitOptions.RemoveEmptyEntries)
				.Where(static path => path.EndsWith(".json", StringComparison.Ordinal))
				.DistinctBy(static path => path[..path.LastIndexOf('/')], StringComparer.Ordinal)
				.Select(path => head + ":" + path),
		];
		List<string> devices = new(names.Length);
		foreach (string[] batch in names.Chunk(READ_BATCH))
		{
			List<byte[]> blobs = await ReadBlobsAsync(git, batch, cancellationToken).ConfigureAwait(false);
			devices.AddRange(blobs.Select(static blob => GitArchiveFiles.ReadMetadata(blob).DeviceKey));
		}

		devices.Sort(StringComparer.Ordinal);
		return devices;
	}
}
