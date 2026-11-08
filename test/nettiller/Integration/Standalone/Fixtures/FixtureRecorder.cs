// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// Records the fixture of a platform from a live session: runs the scenario of the platform on a real device through the recording decorator, takes the host-specific and secret text out of the transcript and of the results, checks that the replay of the scrubbed transcript gives the
/// results of the live run, and only then writes the two fixture files.
/// </summary>
/// <remarks>
/// <para>
/// <b>Opt in.</b> Nothing is recorded unless <see cref="LiveClient.RECORD_VARIABLE"/> names a directory (<see cref="RequireSwitch"/>); the live classes that call <see cref="RecordAsync(RecordedPlatform, SshTarget, string, CancellationToken)"/> skip their recording test otherwise, so CI and the plain
/// Docker tier write no file.
/// </para>
/// <para>
/// <b>Nothing is faked.</b> The fixture is what the device sent, with the text that the rules of <see cref="FixtureScrubber"/> replace taken out. A recording whose scrubbed replay does not equal the live run, that cannot be replayed, or that fails <see cref="FixtureChecks"/> is refused with a
/// fixed message and leaves no file; the live session is the only source of a fixture.
/// </para>
/// </remarks>
internal static class FixtureRecorder
{
	/// <summary>Returns the directory that the record switch names, or skips the running test when the switch is off.</summary>
	/// <returns>The full path of the directory that receives the fixtures.</returns>
	public static string RequireSwitch()
	{
		string? directory = LiveClient.RecordDirectory;
		if (directory is null)
		{
			Assert.Skip($"Recording is off: set {LiveClient.RECORD_VARIABLE} to the directory that receives the fixtures to record this platform.");
		}

		return directory;
	}

	/// <summary>Records the fixture of a platform from a live SSH server.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="target">The server.</param>
	/// <param name="directory">The directory that receives the fixture files.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The path of the transcript that was written.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The device type of the server is not the one of the platform, or the recording was refused.</exception>
	public static Task<string> RecordAsync(RecordedPlatform platform, SshTarget target, string directory, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(target);

		if (!string.Equals(target.DeviceType, platform.DeviceType, StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"The server is of the device type {target.DeviceType}, and the {platform.Name} platform is recorded from {platform.DeviceType}.");
		}

		return RecordCoreAsync(platform, target.ToDeviceTarget(), (scratch, configure) => LiveClient.CreateRecording(target, scratch, configure), [target.Password, target.Secret], directory, cancellationToken);
	}

	/// <summary>Records the fixture of a platform from a live lab router.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="router">The router.</param>
	/// <param name="directory">The directory that receives the fixture files.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The path of the transcript that was written.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The device type of the router is not the one of the platform, or the recording was refused.</exception>
	public static Task<string> RecordAsync(RecordedPlatform platform, RouterNode router, string directory, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(router);

		if (!string.Equals(router.Node.DeviceType, platform.DeviceType, StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"The router is of the device type {router.Node.DeviceType}, and the {platform.Name} platform is recorded from {platform.DeviceType}.");
		}

		return RecordCoreAsync(platform, router.Target, (scratch, configure) => LiveClient.CreateRecording(router.Node, scratch, router.RetriesRefusedLogins, configure), [router.Node.Connection.Password], directory, cancellationToken);
	}

	/// <summary>Makes the recording of a session fit to be committed: the fixed session id in the header and the host-specific text taken out of what the device sent.</summary>
	/// <param name="recording">The recording of the live session.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="scrubber">The scrub rules.</param>
	/// <returns>The recording with the fixed session id of the platform and the scrubbed read entries; the offsets and the other entries are as recorded.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The recording ended at its size limit, has several segments, or holds a text that was cut: it cannot be replayed.</exception>
	public static SessionRecording Normalize(SessionRecording recording, RecordedPlatform platform, FixtureScrubber scrubber)
	{
		ArgumentNullException.ThrowIfNull(recording);
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(scrubber);

		if (recording.IsTruncated || recording.SegmentCount != 1 || recording.Entries.Any(static entry => entry.OriginalLength is not null))
		{
			throw new InvalidOperationException($"The recording of {platform.Name} ended at its size limit, has several segments or holds a text that was cut, so it cannot be replayed.");
		}

		return recording with
		{
			Session = recording.Session with { SessionId = RecordedFixtures.SessionId(platform.Name) },
			Entries = scrubber.ScrubReads(recording.Entries),
		};
	}

	/// <summary>Writes a recording as one transcript file with the format of the recording decorator, on a fixed clock, so equal recordings give equal bytes.</summary>
	/// <param name="recording">The recording.</param>
	/// <param name="directory">The directory that receives the file.</param>
	/// <param name="fileName">The name of the file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The path of the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="recording"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="directory"/> or <paramref name="fileName"/> is empty or white space.</exception>
	/// <exception cref="InvalidOperationException">The transcript did not come out as one file.</exception>
	public static async Task<string> WriteAsync(SessionRecording recording, string directory, string fileName, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(recording);
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);
		ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

		_ = Directory.CreateDirectory(directory);
		string work = Directory.CreateTempSubdirectory("nettiller-fixture-").FullName;
		try
		{
			FileSessionTranscriptSink sink = new(new SessionTranscriptFileOptions { Directory = work }, new ManualTimeProvider());
			ISessionTranscript transcript = await sink.OpenAsync(recording.Session, cancellationToken).ConfigureAwait(false);
			await using (transcript.ConfigureAwait(false))
			{
				foreach (TranscriptEntry entry in recording.Entries)
				{
					await transcript.AppendAsync(entry, cancellationToken).ConfigureAwait(false);
				}
			}

			string[] files = Directory.GetFiles(work, "*.ndjson");
			if (files.Length != 1)
			{
				throw new InvalidOperationException($"The transcript came out as {files.Length} files; one was expected.");
			}

			string destination = Path.Combine(directory, fileName);
			File.Move(files[0], destination, overwrite: true);
			return destination;
		}
		finally
		{
			Directory.Delete(work, recursive: true);
		}
	}

	private static async Task<string> RecordCoreAsync(
		RecordedPlatform platform,
		DeviceTarget target,
		Func<string, Action<INetTillerBuilder>, LiveClient> create,
		IEnumerable<string?> secrets,
		string directory,
		CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);

		SecretMasker masker = new(secrets);
		string scratch = Directory.CreateTempSubdirectory("nettiller-record-").FullName;
		try
		{
			IReadOnlyList<RecordedResult> liveResults;
			IReadOnlyList<string> files;
			using (LiveClient live = create(scratch, static builder => _ = builder.UseTextExtractTemplates(static templates => templates.AddEveryTemplate())))
			{
				liveResults = await live.Client
					.ExecuteAsync(target, (session, token) => RecordedScenario.RunAsync(session, platform, token), cancellationToken)
					.ConfigureAwait(false);
				files = live.RecordedFiles;
			}

			if (files.Count != 1)
			{
				throw new InvalidOperationException($"The live session of {platform.Name} left {files.Count} recording files; one was expected.");
			}

			SessionRecording raw = await TranscriptReader.ReadFilesAsync(files, cancellationToken).ConfigureAwait(false);
			string[] hostNames = platform.HostNameCommand is { } command
				? [.. liveResults.Where(result => string.Equals(result.Command, command, StringComparison.Ordinal)).Select(static result => result.Output.Trim())]
				: [];
			FixtureScrubber scrubber = new(hostNames);
			IReadOnlyList<RecordedResult> expected = RecordedScenario.Scrub(liveResults, masker, scrubber);

			// The transcript is written to a staging folder first, read back, and replayed there: the files of the fixture folder are written only when everything holds.
			string staging = Path.Combine(scratch, "staging");
			string stagedSession = await WriteAsync(Normalize(raw, platform, scrubber), staging, platform.Name + RecordedFixtures.SESSION_SUFFIX, cancellationToken).ConfigureAwait(false);
			SessionRecording written = await TranscriptReader.ReadFilesAsync([stagedSession], cancellationToken).ConfigureAwait(false);
			IReadOnlyList<RecordedResult> replayed = await FixtureReplay.RunAsync(platform, written, cancellationToken).ConfigureAwait(false);
			string[] expectedLines = RecordedScenario.ToLines(expected);
			RequireSameResults(platform, expectedLines, RecordedScenario.ToLines(replayed));
			IReadOnlyList<string> problems = FixtureChecks.Problems(platform, written, expected);
			if (problems.Count > 0)
			{
				throw new InvalidOperationException($"The fixture of {platform.Name} was refused and nothing was written: {string.Join(" ", problems)}");
			}

			_ = Directory.CreateDirectory(directory);
			string sessionPath = RecordedFixtures.SessionPath(platform, directory);
			File.Copy(stagedSession, sessionPath, overwrite: true);

			// One line feed ends every line, whatever the platform of the recording, so the committed bytes do not depend on where they were recorded.
			await File.WriteAllTextAsync(RecordedFixtures.ResultsPath(platform, directory), string.Concat(expectedLines.Select(static line => line + "\n")), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken).ConfigureAwait(false);
			return sessionPath;
		}
		finally
		{
			Directory.Delete(scratch, recursive: true);
		}
	}

	private static void RequireSameResults(RecordedPlatform platform, string[] live, string[] replayed)
	{
		for (int index = 0; index < Math.Max(live.Length, replayed.Length); index++)
		{
			string? liveLine = index < live.Length ? live[index] : null;
			string? replayedLine = index < replayed.Length ? replayed[index] : null;
			if (!string.Equals(liveLine, replayedLine, StringComparison.Ordinal))
			{
				string command = platform.Commands.Count > index ? platform.Commands[index].Command : "(none)";
				throw new InvalidOperationException($"The replay of the scrubbed transcript of {platform.Name} differs from the live run at the command {index + 1} ('{command}'): the scrub changed what the driver or the parser sees, or the replay is not faithful. Nothing was written.");
			}
		}
	}
}
