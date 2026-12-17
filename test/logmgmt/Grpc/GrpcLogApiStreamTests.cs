// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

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

	private static readonly DateTimeOffset Now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

	private static WireLogEntry Outside(string message = "outside")
	{
		WireLogEntry entry = WireLogEntryFactory.Valid(message);
		entry.Timestamp = Timestamp.FromDateTimeOffset(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero));
		return entry;
	}

	private static WireLogEntry Inside(string message)
	{
		WireLogEntry entry = WireLogEntryFactory.Valid(message);
		entry.Timestamp = Timestamp.FromDateTimeOffset(Now);
		return entry;
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithOneEntryOutsideTheWindow_StoresTheOthersEndsOkAndReportsTheRejection()
	{
		RecordingLogRepository repository = new();
		RecordingLogger<GrpcLogApi> logger = new();
		GrpcLogApi api = new(repository, Options.Create(new GrpcLogApiOptions { AllowAnonymous = true }), new FixedTimeProvider(Now), logger);
		StubServerCallContext context = new(TestContext.Current.CancellationToken);
		SequenceStreamReader<WireLogEntry> reader = new([Inside("first"), Outside(), Inside("third")]);

		_ = await api.Stream(reader, context).ConfigureAwait(true);

		Assert.Equal(["first", "third"], Assert.Single(repository.Batches).Select(entry => entry.Message));
		Assert.Equal("1", context.ResponseTrailers.GetValue("x-logmgmt-rejected-entries"));
		Assert.Equal("1", context.ResponseTrailers.GetValue("x-logmgmt-rejected-indexes"));
		(LogLevel level, string message) = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, level);
		Assert.Contains("1", message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithNoRejection_AddsNoTrailerAndLogsNothing()
	{
		RecordingLogRepository repository = new();
		RecordingLogger<GrpcLogApi> logger = new();
		GrpcLogApi api = new(repository, Options.Create(new GrpcLogApiOptions { AllowAnonymous = true }), new FixedTimeProvider(Now), logger);
		StubServerCallContext context = new(TestContext.Current.CancellationToken);

		_ = await api.Stream(new SequenceStreamReader<WireLogEntry>([Inside("only")]), context).ConfigureAwait(true);

		Assert.Empty(context.ResponseTrailers);
		Assert.Empty(logger.Entries);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithSixHundredEntriesAndOneOutsideTheWindow_StoresFiveHundredNinetyNineInTwoCalls()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository, null, new FixedTimeProvider(Now));
		List<WireLogEntry> entries = [.. Enumerable.Range(0, 600).Select(index => Inside($"entry-{index}"))];
		entries[10] = Outside();

		_ = await api.Stream(new SequenceStreamReader<WireLogEntry>(entries), new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal([500, 99], repository.Batches.Select(batch => batch.Count));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithManyEntriesOutsideTheWindow_ListsTheFirstTwentyIndexesOnly()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository, null, new FixedTimeProvider(Now));
		StubServerCallContext context = new(TestContext.Current.CancellationToken);
		List<WireLogEntry> entries = [.. Enumerable.Range(0, 25).Select(_ => Outside())];

		_ = await api.Stream(new SequenceStreamReader<WireLogEntry>(entries), context).ConfigureAwait(true);

		Assert.Empty(repository.Batches);
		Assert.Equal("25", context.ResponseTrailers.GetValue("x-logmgmt-rejected-entries"));
		Assert.Equal(string.Join(',', Enumerable.Range(0, 20)), context.ResponseTrailers.GetValue("x-logmgmt-rejected-indexes"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithANullWindow_StoresAnOldEntry()
	{
		RecordingLogRepository repository = new();
		GrpcLogApiOptions options = new() { TimestampMonthsBack = null };
		GrpcLogApi api = new(repository, Options.Create(options), new FixedTimeProvider(Now));

		_ = await api.Stream(new SequenceStreamReader<WireLogEntry>([Outside("old")]), new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(["old"], Assert.Single(repository.Batches).Select(entry => entry.Message));
	}
}
