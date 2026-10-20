// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
		Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), stored.Timestamp);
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
}
