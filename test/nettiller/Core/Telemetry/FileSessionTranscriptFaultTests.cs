// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of what <see cref="FileSessionTranscript"/> tells the session about its store: a fault when the store failed, and no fault for a limit that was reached.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileSessionTranscriptFaultTests : IDisposable
{
	private readonly TempDirectory _temp = new();

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose() => _temp.Dispose();

	private static TranscriptSessionInfo Session => new() { SessionId = Guid.CreateVersion7(), DeviceType = "linux" };

	private static TranscriptEntry Entry(string text) => new(TimeSpan.Zero, TranscriptDirection.Read, text);

	/// <summary>
	/// Verifies that a transcript that wrote its entries reports no fault.
	/// </summary>
	[Fact]
	public async Task IsFaulted_AfterSuccessfulAppends_IsFalse()
	{
		// Arrange
		FileSessionTranscriptSink sink = new(new SessionTranscriptFileOptions { Directory = _temp.Combine("ok") }, _time);
		await using ISessionTranscript transcript = await sink.OpenAsync(Session, Ct);

		// Act
		await transcript.AppendAsync(Entry("hello"), Ct);

		// Assert
		Assert.False(((ISessionTranscriptFaults)transcript).IsFaulted);
	}

	/// <summary>
	/// Verifies that a transcript whose store failed reports the fault, and keeps nothing after it.
	/// </summary>
	[Fact]
	public async Task IsFaulted_WhenTheDirectoryCannotBeCreated_IsTrue()
	{
		// Arrange
		string blocker = _temp.Combine("a-file");
		await File.WriteAllTextAsync(blocker, "not a directory", Ct);
		FileSessionTranscriptSink sink = new(new SessionTranscriptFileOptions { Directory = Path.Combine(blocker, "below") }, _time);
		await using ISessionTranscript transcript = await sink.OpenAsync(Session, Ct);

		// Act
		await transcript.AppendAsync(Entry("hello"), Ct);

		// Assert
		Assert.True(((ISessionTranscriptFaults)transcript).IsFaulted);
	}

	/// <summary>
	/// Verifies that a transcript that reached its size limit is full, not faulted: the limit is a bound the operator chose.
	/// </summary>
	[Fact]
	public async Task IsFaulted_WhenTheSizeLimitIsReached_IsFalse()
	{
		// Arrange
		FileSessionTranscriptSink sink = new(new SessionTranscriptFileOptions { Directory = _temp.Combine("small"), MaxFileBytes = 4096, MaxFilesPerSession = 1 }, _time);
		await using ISessionTranscript transcript = await sink.OpenAsync(Session, Ct);

		// Act
		for (int index = 0; index < 20; index++)
		{
			await transcript.AppendAsync(Entry(new string('x', 1000)), Ct);
		}

		// Assert
		Assert.False(((ISessionTranscriptFaults)transcript).IsFaulted);
	}
}
