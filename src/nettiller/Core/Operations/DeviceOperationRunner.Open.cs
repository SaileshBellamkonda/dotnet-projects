// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the resolved endpoint is experimental; NetTiller.Core implements it

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>The calls that connect: the open of a lease and the one-shot operation.</summary>
internal sealed partial class DeviceOperationRunner
{
	/// <inheritdoc/>
	public async ValueTask<DeviceEndpointLease> OpenEndpointAsync(DeviceEndpointRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		ResolvedEndpoint endpoint = _opener.Resolve(request);
		RefuseUnredacted(request.Descriptor);
		IPayloadRedactor redactor = RedactorFor(endpoint.Protocol);
		DeviceOperationContext context = _opener.CreateContext(DeviceOperationKind.Open, request, endpoint);

		// A filter may fail after the continuation returned, or run it more than once: every lease that was made is tracked so that none but the returned one outlives the call.
		List<DeviceEndpointLease> made = [];
		DeviceEndpointLease? returned = null;
		try
		{
			returned = await _pipeline.RunAsync<DeviceEndpointLease>(
				context,
				async token =>
				{
					DeviceEndpointLease lease = await _opener.OpenAsync(context, endpoint, request, token).ConfigureAwait(false);
					lock (made)
					{
						made.Add(lease);
					}

					context.EndpointSessionId = lease.SessionId;
					await PrepareAsync(lease, request.Descriptor, redactor, token).ConfigureAwait(false);

					return lease;
				},
				cancellationToken).ConfigureAwait(false);
			return returned;
		}
		finally
		{
			DeviceEndpointLease[] surplus;
			lock (made)
			{
				surplus = [.. made.Where(lease => !ReferenceEquals(lease, returned))];
			}

			foreach (DeviceEndpointLease lease in surplus)
			{
				await lease.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	/// <inheritdoc/>
	public async ValueTask<DeviceOperationOutcome<T>> RunAsync<T>(DeviceEndpointRequest request, DeviceOperationSpec spec, Func<DeviceOperationScope, CancellationToken, ValueTask<T>> work, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(spec);
		ArgumentNullException.ThrowIfNull(work);
		Validate(spec);
		cancellationToken.ThrowIfCancellationRequested();

		ResolvedEndpoint endpoint = _opener.Resolve(request);
		RefuseUnredacted(request.Descriptor);
		IPayloadRedactor redactor = RedactorFor(endpoint.Protocol);
		DeviceOperationContext context = CreateContext(endpoint, request.Descriptor.EffectiveTelemetryName, request.Descriptor.NetworkTransport, request.Target.Actor, spec);

		context.FailureSecrets = _opener.SecretsOf(request.Target.Credentials);

		// A refused operation claims no slot and never connects.
		await GovernAsync(context, spec).ConfigureAwait(false);
		return await RunPipelineAsync<T>(
			context,
			spec,
			async token =>
			{
				DeviceEndpointLease lease = await _opener.OpenAsync(context, endpoint, request, token).ConfigureAwait(false);
				await using ConfiguredAsyncDisposable scope = lease.ConfigureAwait(false);
				context.EndpointSessionId = lease.SessionId;
				await PrepareAsync(lease, request.Descriptor, redactor, token).ConfigureAwait(false);
				return await GuardedWorkAsync(context, lease, work, token).ConfigureAwait(false);
			},
			cancellationToken).ConfigureAwait(false);
	}

	// What the lease records with: the redactor of its protocol and, when a sink records, its transcript. A transcript that cannot be opened fails the call, and the caller disposes the lease.
	private async ValueTask PrepareAsync(DeviceEndpointLease lease, DeviceEndpointDescriptor descriptor, IPayloadRedactor redactor, CancellationToken cancellationToken)
	{
		lease.PayloadRedactor = redactor;
		if (_transcripts is not null)
		{
			lease.Transcript = await _transcripts.OpenAsync(lease, lease.Credentials!, descriptor, redactor, cancellationToken).ConfigureAwait(false);
		}
	}
}
