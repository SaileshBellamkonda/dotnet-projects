// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using WireLogEntry = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt;

/// <summary>
/// Proves <see cref="GrpcLogApi.Stream"/> flushes in bounded chunks, keeps what it already wrote when the stream
/// breaks, and rejects a malformed entry as a client error without losing the valid entries before it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class GrpcLogApiStreamTests
{
	private const int ChunkSize = 500;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithMoreEntriesThanOneChunk_WritesBoundedChunksInOrder()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		SequenceStreamReader<WireLogEntry> reader = new(WireLogEntryFactory.ValidRange(1250));

		_ = await api.Stream(reader, new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal([ChunkSize, ChunkSize, 250], repository.Batches.Select(batch => batch.Count));
		string[] messages = [.. repository.Batches.SelectMany(batch => batch).Select(entry => entry.Message)];
		Assert.Equal(Enumerable.Range(0, 1250).Select(index => $"entry-{index}"), messages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithExactlyOneChunk_WritesOneBatchAndNoEmptyTrailingBatch()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		SequenceStreamReader<WireLogEntry> reader = new(WireLogEntryFactory.ValidRange(ChunkSize));

		_ = await api.Stream(reader, new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal([ChunkSize], repository.Batches.Select(batch => batch.Count));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithNoStoredEntries_WritesNothing()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		SequenceStreamReader<WireLogEntry> reader = new([new WireLogEntry { Level = LogEntryLevel.None }]);

		_ = await api.Stream(reader, new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Empty(repository.Batches);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithLevelNoneEntries_DoesNotCountThemTowardsAChunk()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		List<WireLogEntry> entries = WireLogEntryFactory.ValidRange(3);
		entries.Insert(1, new WireLogEntry { Level = LogEntryLevel.None });
		SequenceStreamReader<WireLogEntry> reader = new(entries);

		_ = await api.Stream(reader, new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(["entry-0", "entry-1", "entry-2"], Assert.Single(repository.Batches).Select(entry => entry.Message));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WhenTheStreamFaultsAfterAFullChunk_KeepsTheChunkAlreadyWritten()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		IOException fault = new("connection reset");
		SequenceStreamReader<WireLogEntry> reader = new(WireLogEntryFactory.ValidRange(600), fault);

		IOException thrown = await Assert.ThrowsAsync<IOException>(
			() => api.Stream(reader, new StubServerCallContext(TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Same(fault, thrown);
		Assert.Equal([ChunkSize], repository.Batches.Select(batch => batch.Count));
	}

	[Theory]
	[InlineData("ApplicationId", "ApplicationId")]
	[InlineData("ApplicationIdEmpty", "ApplicationId")]
	[InlineData("ApplicationIdZero", "ApplicationId")]
	[InlineData("Timestamp", "Timestamp")]
	[InlineData("TimestampOutOfRange", "Timestamp")]
	[InlineData("Message", "Message")]
	[InlineData("Level", "Level")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithAMalformedEntry_WritesTheValidEntriesBeforeItThenThrowsInvalidArgument(string invalidField, string expectedFieldName)
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		List<WireLogEntry> entries = WireLogEntryFactory.ValidRange(3);
		entries.Add(WireLogEntryFactory.Invalid(invalidField));
		entries.AddRange(WireLogEntryFactory.ValidRange(2));
		SequenceStreamReader<WireLogEntry> reader = new(entries);

		RpcException exception = await Assert.ThrowsAsync<RpcException>(
			() => api.Stream(reader, new StubServerCallContext(TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Equal(StatusCode.InvalidArgument, exception.StatusCode);
		Assert.Contains(expectedFieldName, exception.Status.Detail, StringComparison.Ordinal);
		Assert.Contains("index 3", exception.Status.Detail, StringComparison.Ordinal);
		Assert.Equal(["entry-0", "entry-1", "entry-2"], Assert.Single(repository.Batches).Select(entry => entry.Message));
	}
}
