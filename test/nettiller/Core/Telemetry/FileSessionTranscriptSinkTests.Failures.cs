// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

public sealed partial class FileSessionTranscriptSinkTests
{
	/// <summary>
	/// Verifies that a failure to create the directory never reaches the session: the append returns, one Warning with the exception type (not its text and not the path) is logged, and the later entries cost nothing and log
	/// nothing more.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenTheDirectoryCannotBeCreated_DisablesTheTranscriptAndReportsOnce()
	{
		// Arrange
		string blocker = _temp.WriteFile("blocker", [1, 2, 3]);
		FileSessionTranscriptSink sink = NewSink(directory: Path.Combine(blocker, "below-a-file"));
		await using ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct);

		// Act
		Exception? first = await Record.ExceptionAsync(async () => await transcript.AppendAsync(Entry("one"), Ct));
		Exception? second = await Record.ExceptionAsync(async () => await transcript.AppendAsync(Entry("two"), Ct));
		await transcript.DisposeAsync();

		// Assert
		Assert.Null(first);
		Assert.Null(second);
		LoggedEvent warning = Assert.Single(_logger.Events);
		Assert.Equal(9100, warning.EventId);
		Assert.Equal(LogLevel.Warning, warning.Level);
		Assert.Equal(TranscriptFailureCause.Directory, warning.State["Cause"]);
		Assert.Contains((string)warning.State["ExceptionType"]!, _directoryFailures);
		Assert.DoesNotContain("blocker", warning.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(_temp.Path, warning.Message, StringComparison.Ordinal);
		Assert.Null(warning.Exception);
	}

	/// <summary>
	/// Verifies that a file that already exists is never opened or overwritten (the file is created exclusively): the transcript is disabled and the existing file is untouched.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenTheFileAlreadyExists_LeavesItAloneAndDisablesTheTranscript()
	{
		// Arrange
		Guid id = Guid.CreateVersion7();
		byte[] original = Encoding.UTF8.GetBytes("precious");
		string planted = _temp.WriteFile(Path.Combine("transcripts", $"20260101T000000Z-{id:N}-1.ndjson"), original);
		FileSessionTranscriptSink sink = NewSink();
		await using ISessionTranscript transcript = await sink.OpenAsync(Session(id: id), Ct);

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () => await transcript.AppendAsync(Entry("overwrite me"), Ct));

		// Assert
		Assert.Null(thrown);
		Assert.Equal(original, await File.ReadAllBytesAsync(planted, Ct));
		LoggedEvent warning = Assert.Single(_logger.Events);
		Assert.Equal(9100, warning.EventId);
		Assert.Equal(TranscriptFailureCause.Open, warning.State["Cause"]);
	}

	/// <summary>
	/// Verifies the confinement: a link planted where the next file would be created, pointing outside the directory, is not followed, and the file it points to is not written.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenALinkIsPlantedAtTheFileName_DoesNotFollowIt()
	{
		// Arrange
		Guid id = Guid.CreateVersion7();
		string outside = _temp.WriteFile("outside.txt", Encoding.UTF8.GetBytes("outside"));
		Directory.CreateDirectory(Root);
		TempDirectory.CreateLinkOrSkip(Path.Combine(Root, $"20260101T000000Z-{id:N}-1.ndjson"), outside, directory: false);
		FileSessionTranscriptSink sink = NewSink();
		await using ISessionTranscript transcript = await sink.OpenAsync(Session(id: id), Ct);

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () => await transcript.AppendAsync(Entry("through the link"), Ct));

		// Assert
		Assert.Null(thrown);
		Assert.Equal("outside", await File.ReadAllTextAsync(outside, Ct));
		Assert.Equal(9100, Assert.Single(_logger.Events).EventId);
	}

	/// <summary>
	/// Verifies that a directory configured as a link is the operator's choice and is used: the files land in its target and nowhere else.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenTheConfiguredDirectoryIsALink_WritesIntoItsTarget()
	{
		// Arrange
		string target = _temp.Combine("real");
		Directory.CreateDirectory(target);
		string link = _temp.Combine("alias");
		TempDirectory.CreateLinkOrSkip(link, target, directory: true);
		FileSessionTranscriptSink sink = NewSink(directory: link);

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct))
		{
			await transcript.AppendAsync(Entry("hello"), Ct);
		}

		// Assert
		Assert.Single(Directory.GetFiles(target));
		Assert.DoesNotContain(_logger.Events, static e => e.Level >= LogLevel.Warning);
	}

	/// <summary>
	/// Verifies that on Unix a transcript is readable by its owner only, because it holds device output.
	/// </summary>
	[Fact]
	public async Task AppendAsync_OnUnix_CreatesTheFileForTheOwnerOnly()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes do not exist on Windows (the ACL of the directory applies).");
		FileSessionTranscriptSink sink = NewSink();

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct))
		{
			await transcript.AppendAsync(Entry("x"), Ct);
		}

		// Assert
		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Assert.Single(Files())));
		}
	}

	/// <summary>
	/// Verifies that the log lines of the sink name the session and numbers only: the file created is a Debug line without a path, and no line carries the text of an entry.
	/// </summary>
	[Fact]
	public async Task Logs_NeverCarryAPathOrTheTextOfAnEntry()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink(4096, maxFiles: 1);
		Guid id = Guid.CreateVersion7();

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(id: id), Ct))
		{
			for (int index = 0; index < 20; index++)
			{
				await transcript.AppendAsync(Entry("ENTRY-TEXT-" + new string('q', 400)), Ct);
			}
		}

		// Assert
		Assert.Equal([9102, 9101], _logger.Events.Select(static e => e.EventId));
		Assert.DoesNotContain("ENTRY-TEXT", _logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain(_temp.Path, _logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain(".ndjson", _logger.AllText, StringComparison.Ordinal);
		Assert.All(_logger.Events, e => Assert.Equal(id, e.State["SessionId"]));
	}

	/// <summary>
	/// Verifies that a logger that throws does not make the transcript fail.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenTheLoggerThrows_StillWrites()
	{
		// Arrange
		FileSessionTranscriptSink sink = new(new SessionTranscriptFileOptions { Directory = Root, MaxFileBytes = 4096, MaxFilesPerSession = 1 }, _time, new ThrowingLogger());

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () =>
		{
			await using ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct);
			for (int index = 0; index < 20; index++)
			{
				await transcript.AppendAsync(Entry(new string('q', 400)), Ct);
			}
		});

		// Assert
		Assert.Null(thrown);
		Assert.Single(Files());
	}
}
