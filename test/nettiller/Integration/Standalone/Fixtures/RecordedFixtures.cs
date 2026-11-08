// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// Where the committed fixtures of the recorded platforms are and how they are read: for each platform one transcript (<c>{name}.session.ndjson</c>, the session as the recording decorator writes it, with the host-specific text taken out) and the results of the live run
/// (<c>{name}.results.ndjson</c>, one line of JSON for each command).
/// </summary>
/// <remarks>The files are copied to the output folder of the test project by the project file, under <c>Fixtures/Transcripts</c>; the tests read them from there and never from the source tree.</remarks>
internal static class RecordedFixtures
{
	/// <summary>The end of the file name of the transcript of a platform.</summary>
	internal const string SESSION_SUFFIX = ".session.ndjson";

	/// <summary>The end of the file name of the results of the live run of a platform.</summary>
	internal const string RESULTS_SUFFIX = ".results.ndjson";

	/// <summary>Gets the folder of the committed fixtures in the output folder of the test project.</summary>
	/// <value>The full path of the folder; the folder does not exist while no fixture is committed.</value>
	public static string Folder { get; } = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Transcripts");

	/// <summary>Gets the path of the transcript of a platform.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="folder">The folder, or <see langword="null"/> for <see cref="Folder"/>.</param>
	/// <returns>The path of the file, which may not exist.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/> is <see langword="null"/>.</exception>
	public static string SessionPath(RecordedPlatform platform, string? folder = null)
	{
		ArgumentNullException.ThrowIfNull(platform);

		return Path.Combine(folder ?? Folder, platform.Name + SESSION_SUFFIX);
	}

	/// <summary>Gets the path of the results of the live run of a platform.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="folder">The folder, or <see langword="null"/> for <see cref="Folder"/>.</param>
	/// <returns>The path of the file, which may not exist.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/> is <see langword="null"/>.</exception>
	public static string ResultsPath(RecordedPlatform platform, string? folder = null)
	{
		ArgumentNullException.ThrowIfNull(platform);

		return Path.Combine(folder ?? Folder, platform.Name + RESULTS_SUFFIX);
	}

	/// <summary>Lists the fixture files in the folder.</summary>
	/// <returns>The file names, without a folder, in ordinal order; empty while the folder does not exist.</returns>
	public static IReadOnlyList<string> FileNames() =>
		Directory.Exists(Folder) ? [.. Directory.GetFiles(Folder, "*.ndjson").Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)] : [];

	/// <summary>
	/// Looks for the two files of a platform in a folder and decides what the running test does: it returns when both files are there; it fails when only one of them is; when neither is there it fails if the platform is marked committed and skips with the reason if it is not.
	/// </summary>
	/// <param name="platform">The platform.</param>
	/// <param name="folder">The folder to look in, or <see langword="null"/> for <see cref="Folder"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/> is <see langword="null"/>.</exception>
	public static void RequireOrSkip(RecordedPlatform platform, string? folder = null)
	{
		ArgumentNullException.ThrowIfNull(platform);

		bool session = File.Exists(SessionPath(platform, folder));
		bool results = File.Exists(ResultsPath(platform, folder));
		if (session && results)
		{
			return;
		}

		if (session != results)
		{
			Assert.Fail($"The fixture of {platform.Name} is incomplete: the transcript and the results of the live run are committed together.");
		}

		if (platform.Committed)
		{
			Assert.Fail($"The fixture of {platform.Name} is marked committed and its files are not in {folder ?? Folder}.");
		}

		Assert.Skip($"No fixture has been recorded for {platform.Name} yet: record it with {LiveClient.RECORD_VARIABLE} set, commit the two files, and mark the platform committed.");
	}

	/// <summary>Reads the transcript of a platform.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <param name="folder">The folder to read from, or <see langword="null"/> for <see cref="Folder"/>.</param>
	/// <returns>The recording.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">The file does not follow the transcript format.</exception>
	public static ValueTask<SessionRecording> ReadSessionAsync(RecordedPlatform platform, CancellationToken cancellationToken, string? folder = null) =>
		TranscriptReader.ReadFilesAsync([SessionPath(platform, folder)], cancellationToken);

	/// <summary>Reads the results of the live run of a platform.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="folder">The folder to read from, or <see langword="null"/> for <see cref="Folder"/>.</param>
	/// <returns>The results, one for each command.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">A line is not a result.</exception>
	public static IReadOnlyList<RecordedResult> ReadResults(RecordedPlatform platform, string? folder = null) => RecordedScenario.FromLines(File.ReadAllLines(ResultsPath(platform, folder)));

	/// <summary>Gets the session id that every fixture of a platform carries in its header, in place of the random one of the recorded session.</summary>
	/// <param name="name">The name of the platform.</param>
	/// <returns>The first sixteen bytes of the SHA-256 hash of a fixed text with the name, as a GUID.</returns>
	/// <exception cref="ArgumentException"><paramref name="name"/> is empty or white space.</exception>
	public static Guid SessionId(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("nettiller-fixture:" + name)).AsSpan(0, 16));
	}
}
