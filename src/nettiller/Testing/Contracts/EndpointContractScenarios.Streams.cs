// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0004 // the scenarios run the experimental operation streams

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class EndpointContractScenarios
{
	private const string NO_STREAMS = "The harness declares no streams.";

	private const string STREAM_ACTIVE = "nettiller.stream.active";

	private const string STREAM_EVENTS = "nettiller.stream.events";

	private static async Task StreamPolicyAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsStreams, NO_STREAMS);
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		DeviceOperationSpec spec = SubscribeSpec(harness, request);
		DeviceEndpointLease lease = await OpenAsync(harness, request, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable scope = lease.ConfigureAwait(false);
		long sent = harness.Device.BytesReceived;

		harness.Sinks.PolicyVerdict = RecordingVerdict.Deny;
		await StreamRefusedAsync(harness.Runner, lease, spec, "The stream that the policy refuses", cancellationToken).ConfigureAwait(false);
		ContractCheck.Equal(sent, harness.Device.BytesReceived, "The bytes sent for a stream that the policy refuses");
		ContractCheck.True(
			EventsOf(harness, spec).Exists(static auditEvent => auditEvent.Outcome == AuditOutcome.Denied && auditEvent.ReasonCode == RecordingSinks.DENIED_CODE),
			"The refusal was not audited as denied with its reason code.");

		harness.Sinks.PolicyVerdict = RecordingVerdict.RequireApproval;
		DeviceEndpointLease unapproved = await ContractCheck.CompletesWithinAsync(
			harness.RunnerWithoutApprovalHook.OpenEndpointAsync(harness.NewRequest(NewHost()), cancellationToken).AsTask(), _bound, "The open", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable unapprovedScope = unapproved.ConfigureAwait(false);
		await StreamRefusedAsync(harness.RunnerWithoutApprovalHook, unapproved, spec, "The stream that nothing can approve", cancellationToken).ConfigureAwait(false);

		// Approved, and with a write gate that would deny: a subscription writes nothing, so the gate has nothing to be asked about.
		harness.Sinks.GateVerdict = RecordingVerdict.Deny;
		ScriptedEventSource<string> source = new();
		DeviceEventStream<string> stream = await OpenStreamAsync(harness, lease, spec, source, options: null, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable streamScope = stream.ConfigureAwait(false);

		ContractCheck.Equal(1, harness.Sinks.ApprovalCalls.Count(call => call.OperationName == spec.Name), "The calls of the approval hook for the stream");
		ContractCheck.Equal(0, harness.Sinks.GateCalls.Count, "The requests of the write gate");
	}

	private static async Task StreamOverflowAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsStreams, NO_STREAMS);
		Subscription open = await SubscribeAsync(harness, harness.NewRequest(NewHost()), cancellationToken, new DeviceStreamOptions { Capacity = 4 }).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable scope = open.ConfigureAwait(false);

		// Nothing reads the stream: the burst alone has to end it.
		open.Source.Emit([.. Enumerable.Range(0, 100).Select(static number => $"event-{number}")]);

		_ = await ContractCheck.ThrowsWithinAsync<DeviceOutputLimitExceededException>(() => open.Stream.Completion, _bound, "The end of the overflowing stream", cancellationToken).ConfigureAwait(false);
		await ContractCheck.CompletesWithinAsync(open.Source.Stopped, _bound, "The end of the read of the device", cancellationToken).ConfigureAwait(false);
		ContractCheck.True(
			EventsOf(harness, open.Spec).Exists(static auditEvent => auditEvent.Outcome == AuditOutcome.Failed && auditEvent.FailureKind == NetTillerFailureKind.OutputLimitExceeded),
			"The overflow was not audited as a failure of the output limit.");
	}

	private static async Task StreamAuditAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsStreams, NO_STREAMS);

		// The consumer disposes the stream. The host does not fail closed, and the start of a stream is audited all the same.
		Subscription disposed = await SubscribeAsync(harness, harness.NewRequest(NewHost()), cancellationToken).ConfigureAwait(false);
		await using (disposed.ConfigureAwait(false))
		{
			ContractCheck.Equal("Started", string.Join(',', EventsOf(harness, disposed).Select(static auditEvent => auditEvent.Outcome)), "The audit events of an open stream");
			disposed.Source.Emit("a");
			ContractCheck.Equal("a", await ReadEventsAsync(disposed.Stream, 1, cancellationToken).ConfigureAwait(false), "The events that were read");

			await ContractCheck.DoesNotThrowAsync(() => disposed.Stream.DisposeAsync().AsTask(), "The disposal").ConfigureAwait(false);
			await ContractCheck.DoesNotThrowAsync(() => disposed.Stream.DisposeAsync().AsTask(), "The second disposal").ConfigureAwait(false);
			AssertOneEnd(harness, disposed);
			await ContractCheck.CompletesWithinAsync(disposed.Source.Stopped, _bound, "The end of the read of the device", cancellationToken).ConfigureAwait(false);
		}

		// The device ends the stream.
		Subscription ended = await SubscribeAsync(harness, harness.NewRequest(NewHost()), cancellationToken).ConfigureAwait(false);
		await using (ended.ConfigureAwait(false))
		{
			ended.Source.Emit("b");
			ended.Source.Complete();
			ContractCheck.Equal("b", await ReadEventsAsync(ended.Stream, int.MaxValue, cancellationToken).ConfigureAwait(false), "The events that were read");
			await ContractCheck.CompletesWithinAsync(ended.Stream.Completion, _bound, "The end of the stream", cancellationToken).ConfigureAwait(false);
			await ContractCheck.DoesNotThrowAsync(() => ended.Stream.DisposeAsync().AsTask(), "The disposal of an ended stream").ConfigureAwait(false);
			ContractCheck.Equal("Started,Succeeded", string.Join(',', EventsOf(harness, ended).Select(static auditEvent => auditEvent.Outcome)), "The audit events of a stream that the device ended");
		}

		// The device fails while the consumer disposes.
		Subscription raced = await SubscribeAsync(harness, harness.NewRequest(NewHost()), cancellationToken).ConfigureAwait(false);
		await using (raced.ConfigureAwait(false))
		{
			await ContractCheck.CompletesWithinAsync(
				Task.WhenAll(Task.Run(() => raced.Source.Fail(new DeviceReadException("failure-fake")), cancellationToken), raced.Stream.DisposeAsync().AsTask()), _bound, "The disposal", cancellationToken).ConfigureAwait(false);
			await EndedAsync(raced.Stream, cancellationToken).ConfigureAwait(false);
			AssertOneEnd(harness, raced);
		}

		// The lease of the stream is disposed.
		Subscription released = await SubscribeAsync(harness, harness.NewRequest(NewHost()), cancellationToken).ConfigureAwait(false);
		await using (released.ConfigureAwait(false))
		{
			await ContractCheck.DoesNotThrowAsync(() => released.Lease.DisposeAsync().AsTask(), "The disposal of the lease").ConfigureAwait(false);
			await EndedAsync(released.Stream, cancellationToken).ConfigureAwait(false);
			await ContractCheck.CompletesWithinAsync(released.Source.Stopped, _bound, "The end of the read of the device", cancellationToken).ConfigureAwait(false);
			AssertOneEnd(harness, released);
		}
	}

	private static async Task StreamLostLeaseAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsStreams, NO_STREAMS);
		ContractCheck.Requires(harness.Capabilities.CanLoseLeases, "The harness cannot cut a lease.");
		using CancellationTokenSource end = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Subscription open = await SubscribeAsync(harness, harness.NewRequest(NewHost()), cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable scope = open.ConfigureAwait(false);
		Task running = harness.Runner.RunAsync<string>(
			open.Lease,
			harness.ReadSpec,
			async (_, token) =>
			{
				started.SetResult();
				await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(false);
				return string.Empty;
			},
			end.Token).AsTask();
		await ContractCheck.CompletesWithinAsync(started.Task, _bound, "The start of the work", cancellationToken).ConfigureAwait(false);

		await harness.LoseLeasesAsync().ConfigureAwait(false);

		try
		{
			_ = await ContractCheck.ThrowsWithinAsync<DeviceConnectionException>(() => running, _bound, "The operation of a lost lease", cancellationToken).ConfigureAwait(false);
			_ = await ContractCheck.ThrowsWithinAsync<DeviceConnectionException>(() => open.Stream.Completion, _bound, "The stream of a lost lease", cancellationToken).ConfigureAwait(false);
			await ContractCheck.CompletesWithinAsync(open.Source.Stopped, _bound, "The end of the read of the device", cancellationToken).ConfigureAwait(false);
			ContractCheck.Equal("Started,Failed", string.Join(',', EventsOf(harness, open).Select(static auditEvent => auditEvent.Outcome)), "The audit events of the stream of a lost lease");
		}
		finally
		{
			// A runner that did not end the work is not left with it.
			await end.CancelAsync().ConfigureAwait(false);
		}
	}

	private static async Task StreamPoolGroupAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsStreams, NO_STREAMS);
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		DeviceEndpointRequest streaming = request with { PoolGroup = $"{request.Descriptor.Key}-stream" };
		Subscription open = await SubscribeAsync(harness, streaming, cancellationToken).ConfigureAwait(false);
		await using (open.ConfigureAwait(false))
		{
			DeviceOperationOutcome<string> outcome = await RunAsync(harness, harness.Runner, harness.ReadSpec, cancellationToken, request).ConfigureAwait(false);
			ContractCheck.True(outcome.Executed, "An operation did not run beside an open stream.");
			await RefusedAsBusyAsync(harness, streaming, "A second lease of the group while a stream holds it", cancellationToken).ConfigureAwait(false);

			open.Source.Emit("a");
			ContractCheck.Equal("a", await ReadEventsAsync(open.Stream, 1, cancellationToken).ConfigureAwait(false), "The events that were read");
		}

		await OpenAndCloseAsync(harness.Runner, streaming, cancellationToken).ConfigureAwait(false);
	}

	private static async Task StreamMetricsAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsStreams, NO_STREAMS);
		Subscription open = await SubscribeAsync(harness, harness.NewRequest(NewHost()), cancellationToken).ConfigureAwait(false);
		await using (open.ConfigureAwait(false))
		{
			ContractCheck.Equal("1", Active(), "The changes of the count of open streams after the open");
			open.Source.Emit("a", "b", "c");
			ContractCheck.Equal("a|b|c", await ReadEventsAsync(open.Stream, 3, cancellationToken).ConfigureAwait(false), "The events that were read");
		}

		ContractCheck.Equal("1,-1", Active(), "The changes of the count of open streams after the disposal");
		List<RecordedMeasurement> measured = [.. harness.Sinks.Measurements.Where(static measurement => measurement.Instrument is STREAM_ACTIVE or STREAM_EVENTS)];
		ContractCheck.Equal(3d, measured.Where(static measurement => measurement.Instrument == STREAM_EVENTS).Sum(static measurement => measurement.Value), "The events that were counted");
		string tags = string.Join(',', new[] { NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME }.Order(StringComparer.Ordinal));
		foreach (RecordedMeasurement measurement in measured)
		{
			ContractCheck.Equal(tags, string.Join(',', measurement.Tags.Keys.Order(StringComparer.Ordinal)), $"The tags of {measurement.Instrument}");
		}

		string Active() => string.Join(',', harness.Sinks.Measurements.Where(static measurement => measurement.Instrument == STREAM_ACTIVE).Select(static measurement => measurement.Value));
	}

	private static async Task StreamCancelAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsStreams, NO_STREAMS);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		Subscription open = await SubscribeAsync(harness, request, cancellationToken, caller: cancel.Token).ConfigureAwait(false);
		await using (open.ConfigureAwait(false))
		{
			Task reading = ReadEventsAsync(open.Stream, 1, cancel.Token);

			await cancel.CancelAsync().ConfigureAwait(false);

			_ = await ContractCheck.ThrowsWithinAsync<OperationCanceledException>(() => reading, _bound, "The canceled read", cancellationToken).ConfigureAwait(false);
			await ContractCheck.CompletesWithinAsync(open.Source.Stopped, _bound, "The end of the read of the device", cancellationToken).ConfigureAwait(false);
			await EndedAsync(open.Stream, cancellationToken).ConfigureAwait(false);
			await ContractCheck.DoesNotThrowAsync(() => open.Stream.DisposeAsync().AsTask(), "The disposal of a canceled stream").ConfigureAwait(false);
			AssertOneEnd(harness, open);
		}

		await OpenAndCloseAsync(harness.Runner, request, cancellationToken).ConfigureAwait(false);
	}

	// A subscription of the protocol of the request: the read of the harness as a long-lived one, under a name of its own so that its audit events are told apart.
	private static DeviceOperationSpec SubscribeSpec(IEndpointContractHarness harness, DeviceEndpointRequest request) =>
		harness.ReadSpec with { Name = $"{request.Descriptor.Key}.subscribe", Access = DeviceOperationAccess.Subscribe };

	private static async Task<DeviceEventStream<string>> OpenStreamAsync(
		IEndpointContractHarness harness, DeviceEndpointLease lease, DeviceOperationSpec spec, ScriptedEventSource<string> source, DeviceStreamOptions? options, CancellationToken cancellationToken)
	{
		DeviceEventStream<string>? stream = null;
		await ContractCheck.CompletesWithinAsync(
			ContractCheck.DoesNotThrowAsync(
				async () => stream = await harness.Runner.OpenStreamAsync(lease, spec, (_, token) => ValueTask.FromResult(source.ReadAsync(token)), options, cancellationToken).ConfigureAwait(false), "The open of the stream"),
			_bound, "The open of the stream", cancellationToken).ConfigureAwait(false);
		return ContractCheck.NotNull(stream, "The stream");
	}

	// Opens a lease and a stream on it. The caller's token is the one the stream is opened with; the lease is opened with that of the scenario.
	private static async Task<Subscription> SubscribeAsync(
		IEndpointContractHarness harness, DeviceEndpointRequest request, CancellationToken cancellationToken, DeviceStreamOptions? options = null, CancellationToken? caller = null)
	{
		DeviceOperationSpec spec = SubscribeSpec(harness, request);
		ScriptedEventSource<string> source = new();
		DeviceEndpointLease lease = await OpenAsync(harness, request, cancellationToken).ConfigureAwait(false);
		try
		{
			DeviceEventStream<string> stream = await OpenStreamAsync(harness, lease, spec, source, options, caller ?? cancellationToken).ConfigureAwait(false);
			return new Subscription(request, spec, lease, source, stream);
		}
		catch
		{
			await lease.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	// The stream is refused as unsupported, and the events were never asked for.
	private static async Task StreamRefusedAsync(IDeviceOperationRunner runner, DeviceEndpointLease lease, DeviceOperationSpec spec, string subject, CancellationToken cancellationToken)
	{
		bool opened = false;
		ScriptedEventSource<string> source = new();
		_ = await ContractCheck.ThrowsWithinAsync<DeviceUnsupportedException>(
			() => runner.OpenStreamAsync(
				lease,
				spec,
				(_, token) =>
				{
					opened = true;
					return ValueTask.FromResult(source.ReadAsync(token));
				},
				cancellationToken: cancellationToken).AsTask(),
			_bound, subject, cancellationToken).ConfigureAwait(false);
		ContractCheck.False(opened, $"{subject}: the operation was started although it was refused.");
	}

	// Reads until the count is reached or the stream ends.
	private static async Task<string> ReadEventsAsync(DeviceEventStream<string> stream, int count, CancellationToken cancellationToken)
	{
		List<string> read = [];
		// The wait takes no token: the read has to observe it itself, and a wait that observed it too would hide a stream that does not.
		await ContractCheck.CompletesWithinAsync(ReadAsync(cancellationToken), _bound, "The read of the events", CancellationToken.None).ConfigureAwait(false);
		return string.Join('|', read);

		async Task ReadAsync(CancellationToken cancellationToken)
		{
			await foreach (string item in stream.ReadAllAsync(cancellationToken).ConfigureAwait(false))
			{
				read.Add(item);
				if (read.Count == count)
				{
					break;
				}
			}
		}
	}

	// The stream has ended, whichever way.
	private static async Task EndedAsync(DeviceEventStream<string> stream, CancellationToken cancellationToken) =>
		_ = await ContractCheck.CompletesWithinAsync(Task.WhenAny(stream.Completion), _bound, "The end of the stream", cancellationToken).ConfigureAwait(false);

	// The audit events of one stream: the scenarios give each stream a device of its own.
	private static List<AuditEvent> EventsOf(IEndpointContractHarness harness, Subscription open) =>
		[.. EventsOf(harness, open.Spec).Where(auditEvent => string.Equals(auditEvent.Host, open.Request.Target.Host, StringComparison.Ordinal))];

	// The start and one end, both of the operation of the stream.
	private static void AssertOneEnd(IEndpointContractHarness harness, Subscription open)
	{
		List<AuditEvent> events = EventsOf(harness, open);
		ContractCheck.True(
			events is [{ Outcome: AuditOutcome.Started }, { Outcome: not AuditOutcome.Started }],
			$"A stream is audited when it starts and once when it ends, and this one was audited as: {string.Join(',', events.Select(static auditEvent => auditEvent.Outcome))}.");
		AssertTyped(events, open.Spec, open.Request);
	}

	// One open stream of a scenario, which disposes the stream and then its lease.
	private sealed record Subscription(
		DeviceEndpointRequest Request, DeviceOperationSpec Spec, DeviceEndpointLease Lease, ScriptedEventSource<string> Source, DeviceEventStream<string> Stream) : IAsyncDisposable
	{
		public async ValueTask DisposeAsync()
		{
			await Stream.DisposeAsync().ConfigureAwait(false);
			await Lease.DisposeAsync().ConfigureAwait(false);
		}
	}
}
