// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.ExceptionServices;

#pragma warning disable GBNP0004 // operation streams are experimental; NetTiller.Core implements them

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>The long-lived operations, whose result is a stream of events.</summary>
internal sealed partial class DeviceOperationRunner
{
	/// <inheritdoc/>
	public async ValueTask<DeviceEventStream<TEvent>> OpenStreamAsync<TEvent>(
		DeviceEndpointLease lease,
		DeviceOperationSpec spec,
		Func<DeviceOperationScope, CancellationToken, ValueTask<IAsyncEnumerable<TEvent>>> open,
		DeviceStreamOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lease);
		ArgumentNullException.ThrowIfNull(spec);
		ArgumentNullException.ThrowIfNull(open);
		ValidateStream(spec);
		cancellationToken.ThrowIfCancellationRequested();

		DeviceOperationContext context = CreateContext(lease, spec);
		context.IsStream = true;
		await GovernAsync(context, spec).ConfigureAwait(false);

		StreamRun<TEvent> run = new(open, options ?? new DeviceStreamOptions(), _timeProvider, _telemetry);

		// The pass lasts as long as the stream, so it is not awaited here: it tells the run how it ended.
		_ = run.PassAsync(caller => RunPipelineAsync<bool>(context, spec, token => GuardedWorkAsync(context, lease, run.WorkAsync, token), caller).AsTask(), cancellationToken);
		DeviceEventStream<TEvent> stream = await run.Opened.ConfigureAwait(false);
		if (!lease.TryAttach(stream, stream.Completion))
		{
			await stream.DisposeAsync().ConfigureAwait(false);
			ObjectDisposedException.ThrowIf(condition: true, lease);
		}

		return stream;
	}

	private static void ValidateStream(DeviceOperationSpec spec)
	{
		Validate(spec);
		if (spec.Access != DeviceOperationAccess.Subscribe || spec.DryRun)
		{
			throw new ArgumentException(INVALID_SPEC_MESSAGE + "A stream is a subscription and no dry run.", nameof(spec));
		}
	}

	// One stream and the one pass through the pipeline that lasts as long as it does: the work hands the stream out and then waits for the end of the events, so the filters write their records and end their spans there.
	private sealed class StreamRun<TEvent>(
		Func<DeviceOperationScope, CancellationToken, ValueTask<IAsyncEnumerable<TEvent>>> open, DeviceStreamOptions options, TimeProvider timeProvider, NetTillerTelemetry telemetry)
	{
		private readonly TaskCompletionSource<DeviceEventStream<TEvent>> _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly TaskCompletionSource<Exception?> _eventsEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly TaskCompletionSource<Exception?> _passEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _started;

		// The stream, or the failure of a pass that ended without one.
		internal Task<DeviceEventStream<TEvent>> Opened => _opened.Task;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller of the open disposes the stream, and the lease disposes what the caller leaves.")]
		internal async ValueTask<bool> WorkAsync(DeviceOperationScope scope, CancellationToken cancellationToken)
		{
			if (Interlocked.Exchange(ref _started, 1) != 0)
			{
				throw new InvalidOperationException("A filter ran the operation of a stream a second time.");
			}

			// The stream owns the source from its start: it cancels it to stop the events.
			CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			DeviceEventStream<TEvent> stream;
			string deviceType = NetTillerTagValues.DeviceType(scope.Context.DeviceType);
			string? protocol = scope.Context.TelemetryName ?? scope.Context.TransportName;

			// The health counts by the key of the protocol, which a typed operation of the runner always has.
			string protocolKey = scope.Context.Protocol!;
			try
			{
				IAsyncEnumerable<TEvent> events = await open(scope, stop.Token).ConfigureAwait(false)
					?? throw new InvalidOperationException("The operation of the stream returned no events.");

				// Counted from here to the end of the events, which every way a stream can end passes.
				telemetry.StreamOpened(deviceType, protocol);
				telemetry.HealthCounters.Protocols.StreamOpened(protocolKey);
				stream = DeviceEventStream<TEvent>.Start(events, options, stop, timeProvider, EndAsync, () => telemetry.StreamEventDelivered(deviceType, protocol));
			}
			catch
			{
				stop.Dispose();
				throw;
			}

			if (!_opened.TrySetResult(stream))
			{
				// The pass is over already, and with it the caller of the open.
				await stream.DisposeAsync().ConfigureAwait(false);
			}

			Exception? failure = await _eventsEnded.Task.ConfigureAwait(false);

			telemetry.StreamClosed(deviceType, protocol);
			telemetry.HealthCounters.Protocols.StreamClosed(protocolKey);

			// The source has stopped, so the count is final.
			if (stream.DroppedCount is > 0 and long dropped)
			{
				// A typed operation takes its name from the spec, which Validate requires.
				TelemetryLog.StreamEventsDropped(scope.Logger, scope.Context.OperationName!, deviceType, dropped);
			}

			if (failure is not null)
			{
				ExceptionDispatchInfo.Throw(failure);
			}

			return true;
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever the pass throws is handed to the caller of the open, or to the stream.")]
		internal async Task PassAsync(Func<CancellationToken, Task> pass, CancellationToken cancellationToken)
		{
			Exception? failure = null;
			try
			{
				await pass(cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception)
			{
				failure = exception;
			}

			_passEnded.SetResult(failure);

			// This fails the open of a pass that ended without a stream. A stream that is out is ended: a filter can leave before the events end, and they do not go on past the pass.
			if (!_opened.TrySetException(failure ?? new InvalidOperationException("A filter ended the operation without opening the stream.")))
			{
				DeviceEventStream<TEvent> stream = await _opened.Task.ConfigureAwait(false);
				await stream.DisposeAsync().ConfigureAwait(false);
			}
		}

		// The end of the events ends the work, and with it the pass: the stream reports what the pass threw.
		private async ValueTask<Exception?> EndAsync(Exception? failure)
		{
			_eventsEnded.SetResult(failure);
			return await _passEnded.Task.ConfigureAwait(false);
		}
	}
}
