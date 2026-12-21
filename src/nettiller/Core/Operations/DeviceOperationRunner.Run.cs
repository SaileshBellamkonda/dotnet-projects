// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the resolved endpoint is experimental; NetTiller.Core implements it

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>The operation on an open lease: the pipeline, the dry run, the work and what becomes of its failure.</summary>
internal sealed partial class DeviceOperationRunner
{
	/// <summary>The message for a failure that is not a NetTiller failure and happened after a write was sent; it quotes nothing of the failure.</summary>
	internal const string WRITE_FAILED_MESSAGE = "The operation failed after a write was sent, so the state of the device is not known. Read it before repeating the operation.";

	/// <inheritdoc/>
	public async ValueTask<DeviceOperationOutcome<T>> RunAsync<T>(DeviceEndpointLease lease, DeviceOperationSpec spec, Func<DeviceOperationScope, CancellationToken, ValueTask<T>> work, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lease);
		ArgumentNullException.ThrowIfNull(spec);
		ArgumentNullException.ThrowIfNull(work);
		Validate(spec);
		cancellationToken.ThrowIfCancellationRequested();

		DeviceOperationContext context = CreateContext(lease.Endpoint, lease.TelemetryName, lease.NetworkTransport, lease.TargetActor, spec);
		context.EndpointSessionId = lease.SessionId;
		context.FailureSecrets = _opener.SecretsOf(lease.Credentials);
		await GovernAsync(context, spec).ConfigureAwait(false);
		return await RunPipelineAsync<T>(context, spec, token => GuardedWorkAsync(context, lease, work, token), cancellationToken).ConfigureAwait(false);
	}

	// One pass through the pipeline. A dry run returns its plan from inside it, so that it is audited and approved as the operation would be, and the device is never contacted.
	private ValueTask<DeviceOperationOutcome<T>> RunPipelineAsync<T>(
		DeviceOperationContext context, DeviceOperationSpec spec, DeviceOperationContinuation<DeviceOperationOutcome<T>> execute, CancellationToken cancellationToken) =>
		_pipeline.RunAsync<DeviceOperationOutcome<T>>(
			context,
			async token =>
			{
				// The approval filter asks the write gate before its first hook; without that filter it is asked here.
				await context.AdmitAsync(token).ConfigureAwait(false);
				return spec.DryRun
					? new DeviceOperationOutcome<T>(Executed: false, default, spec.PlannedText)
					: await execute(token).ConfigureAwait(false);
			},
			cancellationToken);

	// A protocol that keeps no connection state has no connect that the guards could limit, so each of its operations is one attempt: asked about before the work and told how the work ended. A refusal comes before the work, so it leaves the connection usable.
	private async ValueTask<DeviceOperationOutcome<T>> GuardedWorkAsync<T>(
		DeviceOperationContext context, DeviceEndpointLease lease, Func<DeviceOperationScope, CancellationToken, ValueTask<T>> work, CancellationToken cancellationToken)
	{
		if (!lease.GuardsEveryOperation)
		{
			return await WorkAsync(context, lease, work, cancellationToken).ConfigureAwait(false);
		}

		lease.ThrowIfUnusable();
		return await _opener.GuardOperationAsync(context, lease.CredentialFingerprint, token => WorkAsync(context, lease, work, token).AsTask(), cancellationToken).ConfigureAwait(false);
	}

	// The work sees one token for the caller's cancellation and for the loss of the lease. It has to observe it: work that goes on holds the lease.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Every failure of the work marks the lease, and is rethrown as it is or as what it means for the device.")]
	private async ValueTask<DeviceOperationOutcome<T>> WorkAsync<T>(
		DeviceOperationContext context, DeviceEndpointLease lease, Func<DeviceOperationScope, CancellationToken, ValueTask<T>> work, CancellationToken cancellationToken)
	{
		lease.ThrowIfUnusable();
		DeviceOperationScope scope = new(context, lease, _timeProvider, _logger);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lease.LostToken);
		try
		{
			T value = await work(scope, linked.Token).ConfigureAwait(false);
			if (lease.Transcript is { } transcript)
			{
				// The operation ends only when what it recorded has reached the sinks.
				await transcript.FlushAsync().ConfigureAwait(false);
				transcript.ThrowIfFailed();
			}

			return new DeviceOperationOutcome<T>(Executed: true, value, PlannedText: null);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// The connection may be in an unknown state, so it is not pooled.
			lease.NoteFailure();
			if (lease.Transcript is { } transcript)
			{
				await transcript.RecordFailureAsync(context.OperationName!, ex, _failureClassifier).ConfigureAwait(false);
			}

			if (ReplacementFor(ex, lease, scope, cancellationToken) is { } replacement)
			{
				throw replacement;
			}

			throw;
		}
	}

	// What the caller is given instead of a failure of the work, or null for the failure itself. A lost lease is the loss, whatever the cut connection made the work throw, and nothing that fails after the first write is safe to repeat.
	private Exception? ReplacementFor(Exception failure, DeviceEndpointLease lease, DeviceOperationScope scope, CancellationToken cancellationToken)
	{
		if (failure is OperationCanceledException && cancellationToken.IsCancellationRequested)
		{
			return null;
		}

		if (lease.LostToken.IsCancellationRequested)
		{
			DeviceConnectionException lost = new(DeviceSessionLease.LOST_MESSAGE, failure);
			if (scope.WriteSent)
			{
				lost.MarkAfterChange();
			}

			return lost;
		}

		if (!scope.WriteSent)
		{
			return null;
		}

		if (failure is NetTillerException known)
		{
			// An impact that the exception states itself is kept.
			known.MarkAfterChange();
			return null;
		}

		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure, _failureClassifier);
		return new NetTillerException(WRITE_FAILED_MESSAGE, failure)
		{
			FailureKind = diagnostic.IsClassified ? diagnostic.FailureKind : NetTillerFailureKind.Unknown,
			IsRetriable = false,
			DeviceStateImpact = DeviceStateImpact.Unknown,
		};
	}
}
