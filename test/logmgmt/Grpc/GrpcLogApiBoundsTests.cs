// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using WireLogEntry = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt;

/// <summary>
/// Proves <see cref="GrpcLogApi"/> cuts a text at its bound with a single ellipsis, never splits a surrogate pair, refuses too many properties or a key that is too long, and honours the bounds of its options.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class GrpcLogApiBoundsTests
{
	private const string Ellipsis = "\u2026";

	private static GrpcLogApiOptions SmallBounds() => new()
	{
		AllowAnonymous = true,
		MaximumMessageLength = 10,
		MaximumExceptionLength = 12,
		MaximumPropertyCount = 3,
		MaximumPropertyKeyLength = 5,
		MaximumPropertyValueLength = 8
	};

	private static GrpcLogApi Api(RecordingLogRepository repository, GrpcLogApiOptions? options = null, ILogger<GrpcLogApi>? logger = null) =>
		new(repository, Options.Create(options ?? SmallBounds()), null, logger);

	private static StubServerCallContext Context() => new(TestContext.Current.CancellationToken);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithAMessageOneLongerThanTheBound_StoresItCutWithAnEllipsis()
	{
		RecordingLogRepository repository = new();

		_ = await Api(repository).Write(WireLogEntryFactory.Valid(new string('m', 11)), Context()).ConfigureAwait(true);

		string stored = Assert.Single(repository.Singles).Message;
		Assert.Equal(10, stored.Length);
		Assert.Equal(new string('m', 9) + Ellipsis, stored);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithAMessageExactlyAtTheBound_StoresItUnchanged()
	{
		RecordingLogRepository repository = new();

		_ = await Api(repository).Write(WireLogEntryFactory.Valid(new string('m', 10)), Context()).ConfigureAwait(true);

		Assert.Equal(new string('m', 10), Assert.Single(repository.Singles).Message);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithAnExceptionAndAPropertyValueOverTheirBounds_StoresThemCut()
	{
		RecordingLogRepository repository = new();
		WireLogEntry request = WireLogEntryFactory.Valid();
		request.Exception = new string('e', 13);
		request.Properties["k"] = new string('v', 9);
		request.Properties["exact"] = new string('x', 8);

		_ = await Api(repository).Write(request, Context()).ConfigureAwait(true);

		LogEntry stored = Assert.Single(repository.Singles);
		Assert.Equal(new string('e', 11) + Ellipsis, stored.Exception);
		Assert.Equal(new string('v', 7) + Ellipsis, stored.Properties["k"]);
		Assert.Equal(new string('x', 8), stored.Properties["exact"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithASurrogatePairAtTheCut_DoesNotSplitIt()
	{
		RecordingLogRepository repository = new();
		string message = new string('a', 8) + "\U0001F600" + "bb";

		_ = await Api(repository).Write(WireLogEntryFactory.Valid(message), Context()).ConfigureAwait(true);

		string stored = Assert.Single(repository.Singles).Message;
		Assert.Equal(new string('a', 8) + Ellipsis, stored);
		Assert.True(stored.Length <= 10);
		Assert.DoesNotContain(stored, char.IsSurrogate);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithMoreThanTheMaximumNumberOfProperties_ThrowsInvalidArgumentNamingTheField()
	{
		RecordingLogRepository repository = new();
		WireLogEntry request = WireLogEntryFactory.Valid();
		for (int index = 0; index < 4; index++)
		{
			request.Properties[$"k{index}"] = "v";
		}

		RpcException exception = await Assert.ThrowsAsync<RpcException>(() => Api(repository).Write(request, Context())).ConfigureAwait(true);

		Assert.Equal(StatusCode.InvalidArgument, exception.StatusCode);
		Assert.Contains("Properties", exception.Status.Detail, StringComparison.Ordinal);
		Assert.Empty(repository.Singles);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithAPropertyKeyOneLongerThanTheBound_ThrowsInvalidArgumentNamingTheField()
	{
		RecordingLogRepository repository = new();
		WireLogEntry request = WireLogEntryFactory.Valid();
		request.Properties[new string('k', 6)] = "v";

		RpcException exception = await Assert.ThrowsAsync<RpcException>(() => Api(repository).Write(request, Context())).ConfigureAwait(true);

		Assert.Equal(StatusCode.InvalidArgument, exception.StatusCode);
		Assert.Contains("Properties", exception.Status.Detail, StringComparison.Ordinal);
		Assert.Contains("key", exception.Status.Detail, StringComparison.Ordinal);
		Assert.Empty(repository.Singles);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithTheDefaultOptions_CutsAMessageAtThirtyTwoThousandSevenHundredSixtyEightCharacters()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);

		_ = await api.Write(WireLogEntryFactory.Valid(new string('m', 32769)), Context()).ConfigureAwait(true);

		Assert.Equal(32768, Assert.Single(repository.Singles).Message.Length);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithAnEntryWithTooManyProperties_StoresTheEntriesBeforeItThenThrowsInvalidArgument()
	{
		RecordingLogRepository repository = new();
		WireLogEntry bad = WireLogEntryFactory.Valid("bad");
		for (int index = 0; index < 4; index++)
		{
			bad.Properties[$"k{index}"] = "v";
		}

		RpcException exception = await Assert.ThrowsAsync<RpcException>(
			() => Api(repository).Stream(new SequenceStreamReader<WireLogEntry>([WireLogEntryFactory.Valid("ok"), bad]), Context())).ConfigureAwait(true);

		Assert.Equal(StatusCode.InvalidArgument, exception.StatusCode);
		Assert.Contains("index 1", exception.Status.Detail, StringComparison.Ordinal);
		Assert.Equal(["ok"], Assert.Single(repository.Batches).Select(entry => entry.Message));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithTruncatedEntries_LogsOneWarningForTheCallThatCountsThem()
	{
		RecordingLogRepository repository = new();
		RecordingLogger<GrpcLogApi> logger = new();
		List<WireLogEntry> entries = [WireLogEntryFactory.Valid(new string('a', 11)), WireLogEntryFactory.Valid(new string('b', 12)), WireLogEntryFactory.Valid("fine")];

		_ = await Api(repository, logger: logger).Stream(new SequenceStreamReader<WireLogEntry>(entries), Context()).ConfigureAwait(true);

		Assert.Equal(3, Assert.Single(repository.Batches).Count);
		(LogLevel level, string message) = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, level);
		Assert.Contains("truncated 2 ", message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithoutATimestampWindow_SaysAnyTimeInItsWarning()
	{
		RecordingLogger<GrpcLogApi> logger = new();
		GrpcLogApiOptions options = SmallBounds();
		options.TimestampMonthsBack = null;
		options.TimestampMonthsAhead = null;

		_ = await Api(new RecordingLogRepository(), options, logger)
			.Stream(new SequenceStreamReader<WireLogEntry>([WireLogEntryFactory.Valid(new string('a', 11))]), Context()).ConfigureAwait(true);

		(_, string message) = Assert.Single(logger.Entries, entry => entry.Message.Contains("truncated", StringComparison.Ordinal));
		Assert.Contains("any time", message, StringComparison.Ordinal);
	}
}
