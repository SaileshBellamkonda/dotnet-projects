// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using Microsoft.Extensions.Options;

namespace GoldBull.LogMgmt;

/// <summary>Proves what the ingest of <see cref="GrpcLogApi"/> counts and times, and that no application id is a tag.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GrpcLogApiTelemetryTests
{
	private const string ENTRIES = "logmgmt.ingest.entries";
	private const string REQUESTS = "logmgmt.ingest.requests";
	private const string DURATION = "logmgmt.ingest.duration";
	private const string OUTCOME = "logmgmt.outcome";
	private const string RPC = "logmgmt.rpc";

	private static StubServerCallContext Context() => new(TestContext.Current.CancellationToken);

	private static GrpcLogApi Api(ILogRepository repository) => new(repository, Options.Create(new GrpcLogApiOptions { AllowAnonymous = true }));

	[Fact]
	public async Task AValidWrite_IsOneAcceptedEntry_AndOneTimedRequest()
	{
		using MeasurementRecorder telemetry = new();

		_ = await Api(new RecordingLogRepository()).Write(WireLogEntryFactory.Valid(), Context()).ConfigureAwait(true);

		Assert.Equal(1, telemetry.Sum(ENTRIES, OUTCOME, "accepted"));
		Assert.Equal(1, telemetry.Sum(REQUESTS, RPC, "write"));
		Assert.Equal(1, telemetry.Count(DURATION, RPC, "write"));
		Assert.DoesNotContain(WireLogEntryFactory.ApplicationId.ToString(), telemetry.TagValues);
	}

	[Fact]
	public async Task AnInvalidEntry_IsRejected_AndTheCallFailsAsBefore()
	{
		using MeasurementRecorder telemetry = new();

		RpcException error = await Assert.ThrowsAsync<RpcException>(
			() => Api(new RecordingLogRepository()).Write(WireLogEntryFactory.Invalid("Level"), Context())).ConfigureAwait(true);

		Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
		Assert.Equal(1, telemetry.Sum(ENTRIES, OUTCOME, "rejected_invalid"));
		Assert.Equal(0, telemetry.Sum(ENTRIES, OUTCOME, "accepted"));
	}

	[Fact]
	public async Task AStoreThatFails_CountsTheEntriesAsFailed_AndTheFailureGoesOn()
	{
		using MeasurementRecorder telemetry = new();
		GrpcLogApi api = Api(new FailingRepository());

		await Assert.ThrowsAsync<InvalidOperationException>(() => api.Write(WireLogEntryFactory.Valid(), Context())).ConfigureAwait(true);
		await Assert.ThrowsAsync<InvalidOperationException>(
			() => api.Stream(new SequenceStreamReader<Core.Logging.LogEntry>(WireLogEntryFactory.ValidRange(3)), Context())).ConfigureAwait(true);

		Assert.Equal(4, telemetry.Sum(ENTRIES, OUTCOME, "failed_storage"));
		Assert.Equal(0, telemetry.Sum(ENTRIES, OUTCOME, "accepted"));
	}

	[Fact]
	public async Task AStream_CountsEveryEntry_AcrossItsChunks()
	{
		using MeasurementRecorder telemetry = new();
		List<Core.Logging.LogEntry> entries = WireLogEntryFactory.ValidRange(501);
		Core.Logging.LogEntry old = WireLogEntryFactory.Valid();
		old.Timestamp = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow.AddYears(-2));
		entries.Add(old);

		_ = await Api(new RecordingLogRepository()).Stream(new SequenceStreamReader<Core.Logging.LogEntry>(entries), Context()).ConfigureAwait(true);

		Assert.Equal(501, telemetry.Sum(ENTRIES, OUTCOME, "accepted"));
		Assert.Equal(1, telemetry.Sum(ENTRIES, OUTCOME, "rejected_invalid"));
		Assert.Equal(1, telemetry.Sum(REQUESTS, RPC, "stream"));
		Assert.Equal(1, telemetry.Count(DURATION, RPC, "stream"));
	}

	[Fact]
	public async Task ACall_IsASpan_MarkedWhenItFails()
	{
		ConcurrentQueue<Activity> spans = new();
		using ActivityListener listener = new()
		{
			ShouldListenTo = static source => source.Name == "GoldBull.LogMgmt",
			Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = spans.Enqueue,
		};
		ActivitySource.AddActivityListener(listener);
		using Activity test = new(nameof(ACall_IsASpan_MarkedWhenItFails));
		_ = test.Start();

		await Assert.ThrowsAsync<RpcException>(() => Api(new RecordingLogRepository()).Write(WireLogEntryFactory.Invalid("Message"), Context())).ConfigureAwait(true);

		Activity span = Assert.Single(spans, span => span.TraceId == test.TraceId);
		Assert.Equal("logmgmt.ingest.write", span.OperationName);
		Assert.Equal(ActivityStatusCode.Error, span.Status);
	}

	private sealed class FailingRepository : ILogRepository
	{
		public Task WriteAsync(LogEntry logEntry, CancellationToken cancellationToken = default) => throw new InvalidOperationException("The store is down.");

		public Task WriteAsync(IReadOnlyList<LogEntry> logEntries, CancellationToken cancellationToken = default) => throw new InvalidOperationException("The store is down.");
	}
}
