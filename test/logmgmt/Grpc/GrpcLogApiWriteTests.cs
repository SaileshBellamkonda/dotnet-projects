// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

using WireLogEntry = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt;

/// <summary>Proves <see cref="GrpcLogApi.Write"/> maps a valid entry faithfully and rejects a malformed one as a client error.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class GrpcLogApiWriteTests
{
	[Theory]
	[InlineData(LogEntryLevel.Trace, "Trace")]
	[InlineData(LogEntryLevel.Debug, "Debug")]
	[InlineData(LogEntryLevel.Information, "Information")]
	[InlineData(LogEntryLevel.Warning, "Warning")]
	[InlineData(LogEntryLevel.Error, "Error")]
	[InlineData(LogEntryLevel.Critical, "Critical")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithAValidEntry_StoresItWithTheStoreLevelName(LogEntryLevel level, string expectedLevel)
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		WireLogEntry request = WireLogEntryFactory.Valid("disk full", level);
		request.TraceId = "trace-1";
		request.Properties["key"] = "value";

		_ = await api.Write(request, new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		LogEntry stored = Assert.Single(repository.Singles);
		Assert.Equal(WireLogEntryFactory.ApplicationId, stored.ApplicationId);
		Assert.Equal(expectedLevel, stored.Level);
		Assert.Equal("disk full", stored.Message);
		Assert.Equal("trace-1", stored.TraceId);
		Assert.Equal(request.Timestamp.ToDateTimeOffset(), stored.Timestamp);
		Assert.Equal("value", stored.Properties["key"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithLevelNone_DiscardsTheEntryWithoutValidatingIt()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		WireLogEntry request = new() { Level = LogEntryLevel.None, ApplicationId = "garbage" };

		_ = await api.Write(request, new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Empty(repository.Singles);
	}

	[Theory]
	[InlineData("a")]
	[InlineData("\U0001F600")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithTraceAndSpanIdsAtTheColumnLimits_StoresTheEntry(string character)
	{
		// The store counts characters, so one outside the Basic Multilingual Plane counts once.
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		WireLogEntry request = WireLogEntryFactory.Valid();
		request.TraceId = string.Concat(Enumerable.Repeat(character, 127));
		request.SpanId = string.Concat(Enumerable.Repeat(character, 63));

		_ = await api.Write(request, new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Single(repository.Singles);
	}

	[Theory]
	[InlineData("ApplicationId", "ApplicationId")]
	[InlineData("ApplicationIdEmpty", "ApplicationId")]
	[InlineData("ApplicationIdZero", "ApplicationId")]
	[InlineData("Timestamp", "Timestamp")]
	[InlineData("TimestampOutOfRange", "Timestamp")]
	[InlineData("Message", "Message")]
	[InlineData("Level", "Level")]
	[InlineData("TraceId", "TraceId")]
	[InlineData("SpanId", "SpanId")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithAMalformedField_ThrowsInvalidArgumentNamingTheField(string invalidField, string expectedFieldName)
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		WireLogEntry request = WireLogEntryFactory.Invalid(invalidField);

		RpcException exception = await Assert.ThrowsAsync<RpcException>(
			() => api.Write(request, new StubServerCallContext(TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Equal(StatusCode.InvalidArgument, exception.StatusCode);
		Assert.Contains(expectedFieldName, exception.Status.Detail, StringComparison.Ordinal);
		Assert.Empty(repository.Singles);
	}

	private static readonly DateTimeOffset Now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

	private static WireLogEntry At(DateTimeOffset timestamp, string message = "dated")
	{
		WireLogEntry entry = WireLogEntryFactory.Valid(message);
		entry.Timestamp = Timestamp.FromDateTimeOffset(timestamp);
		return entry;
	}

	[Theory]
	[InlineData("2026-10-01T00:00:00Z")]
	[InlineData("2026-04-30T23:59:59Z")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithATimestampOutsideTheWindow_ThrowsInvalidArgumentAndStoresNothing(string timestamp)
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository, null, new FixedTimeProvider(Now));

		RpcException exception = await Assert.ThrowsAsync<RpcException>(
			() => api.Write(At(DateTimeOffset.Parse(timestamp, CultureInfo.InvariantCulture)), new StubServerCallContext(TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Equal(StatusCode.InvalidArgument, exception.StatusCode);
		Assert.Contains("Timestamp", exception.Status.Detail, StringComparison.Ordinal);
		Assert.Contains("2026-05-01", exception.Status.Detail, StringComparison.Ordinal);
		Assert.Empty(repository.Singles);
	}

	[Theory]
	[InlineData("2026-09-30T23:59:59Z")]
	[InlineData("2026-05-01T00:00:00Z")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithATimestampInsideTheWindow_StoresTheEntry(string timestamp)
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository, null, new FixedTimeProvider(Now));

		_ = await api.Write(At(DateTimeOffset.Parse(timestamp, CultureInfo.InvariantCulture)), new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		_ = Assert.Single(repository.Singles);
	}

	[Theory]
	[InlineData(1, null, 2001, "Timestamp must be not before ")]
	[InlineData(null, 3, 2090, "Timestamp must be before ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_OutsideAWindowOpenOnOneSide_NamesTheOtherSide(int? monthsBack, int? monthsAhead, int year, string expected)
	{
		GrpcLogApiOptions options = new() { TimestampMonthsBack = monthsBack, TimestampMonthsAhead = monthsAhead };
		GrpcLogApi api = new(new RecordingLogRepository(), Options.Create(options), new FixedTimeProvider(Now));

		RpcException error = await Assert.ThrowsAsync<RpcException>(
			() => api.Write(At(new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero)), new StubServerCallContext(TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.StartsWith(expected, error.Status.Detail, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(-62_135_596_801L, 0)]
	[InlineData(0L, -1)]
	[InlineData(0L, 1_000_000_000)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithATimestampThatIsNoPointInTime_IsRefused(long seconds, int nanos)
	{
		RecordingLogRepository repository = new();
		Core.Logging.LogEntry entry = WireLogEntryFactory.Valid();
		entry.Timestamp = new Google.Protobuf.WellKnownTypes.Timestamp { Seconds = seconds, Nanos = nanos };

		RpcException error = await Assert.ThrowsAsync<RpcException>(
			() => new GrpcLogApi(repository).Write(entry, new StubServerCallContext(TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Equal("Timestamp must be present and a valid point in time.", error.Status.Detail);
		Assert.Empty(repository.Singles);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithANullWindow_StoresAnOldAndAFutureEntry()
	{
		RecordingLogRepository repository = new();
		GrpcLogApiOptions options = new() { TimestampMonthsBack = null, TimestampMonthsAhead = null };
		GrpcLogApi api = new(repository, Options.Create(options), new FixedTimeProvider(Now));

		_ = await api.Write(At(new DateTimeOffset(2001, 1, 1, 0, 0, 0, TimeSpan.Zero)), new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);
		_ = await api.Write(At(new DateTimeOffset(2090, 1, 1, 0, 0, 0, TimeSpan.Zero)), new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(2, repository.Singles.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WhenTheClockMovesToANewMonth_MovesTheWindow()
	{
		RecordingLogRepository repository = new();
		FixedTimeProvider clock = new(Now);
		GrpcLogApi api = new(repository, null, clock);
		WireLogEntry entry = At(new DateTimeOffset(2026, 5, 15, 0, 0, 0, TimeSpan.Zero));

		_ = await api.Write(entry, new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);
		clock.Now = new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero);
		RpcException exception = await Assert.ThrowsAsync<RpcException>(
			() => api.Write(entry, new StubServerCallContext(TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Equal(StatusCode.InvalidArgument, exception.StatusCode);
		Assert.Single(repository.Singles);
	}

	private static StubServerCallContext WithIdentity(Guid applicationId)
	{
		StubServerCallContext context = new(TestContext.Current.CancellationToken);
		context.UserState[LogCallIdentity.UserStateKey] = new LogCallIdentity(applicationId);
		return context;
	}

	[Theory]
	[InlineData("")]
	[InlineData("00000000-0000-0000-0000-000000000000")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithAnIdentityAndAnEmptyApplicationId_StoresTheEntryUnderTheIdentity(string claimed)
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		Guid callerId = Guid.Parse("11111111-2222-3333-4444-555555555555");
		WireLogEntry request = WireLogEntryFactory.Valid();
		request.ApplicationId = claimed;

		_ = await api.Write(request, WithIdentity(callerId)).ConfigureAwait(true);

		Assert.Equal(callerId, Assert.Single(repository.Singles).ApplicationId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithAnIdentityAndAForeignApplicationId_ThrowsPermissionDenied()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);

		RpcException exception = await Assert.ThrowsAsync<RpcException>(
			() => api.Write(WireLogEntryFactory.Valid(), WithIdentity(Guid.Parse("11111111-2222-3333-4444-555555555555")))).ConfigureAwait(true);

		Assert.Equal(StatusCode.PermissionDenied, exception.StatusCode);
		Assert.Contains("ApplicationId", exception.Status.Detail, StringComparison.Ordinal);
		Assert.DoesNotContain(WireLogEntryFactory.ApplicationId.ToString(), exception.Status.Detail, StringComparison.Ordinal);
		Assert.Empty(repository.Singles);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithAnIdentityAndTheSameApplicationId_StoresTheEntry()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);

		_ = await api.Write(WireLogEntryFactory.Valid(), WithIdentity(WireLogEntryFactory.ApplicationId)).ConfigureAwait(true);

		Assert.Equal(WireLogEntryFactory.ApplicationId, Assert.Single(repository.Singles).ApplicationId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithoutAnIdentity_StillRefusesAnEmptyApplicationId()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		WireLogEntry request = WireLogEntryFactory.Valid();
		request.ApplicationId = string.Empty;

		RpcException exception = await Assert.ThrowsAsync<RpcException>(
			() => api.Write(request, new StubServerCallContext(TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Equal(StatusCode.InvalidArgument, exception.StatusCode);
	}
}
