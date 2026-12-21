// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the resolved endpoint is experimental; NetTiller.Core implements it

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>The connection test of an endpoint.</summary>
internal sealed partial class DeviceOperationRunner
{
	/// <inheritdoc/>
	public async ValueTask<DeviceProbeResult> ProbeAsync(DeviceEndpointRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		ResolvedEndpoint endpoint = _opener.Resolve(request);
		RefuseUnredacted(request.Descriptor);
		DeviceOperationContext context = _opener.CreateContext(DeviceOperationKind.TestConnection, request, endpoint);

		// Whatever the connect step of the package throws is a failure to connect, so it is noted to be told from a refusal by governance.
		Exception? connectFailure = null;
		DeviceEndpointConnect connect = request.Connect;

		// A connection test takes a connection of its own and goes on when the lease store fails.
		DeviceEndpointRequest probe = request with
		{
			Reuse = false,
			FailOpenOnLeaseStoreFailure = true,
			Connect = async (connectContext, token) =>
			{
				try
				{
					return await connect(connectContext, token).ConfigureAwait(false);
				}
				catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
				{
					connectFailure = ex;
					throw;
				}
			},
		};

		long start = _timeProvider.GetTimestamp();
		Exception? probeFailure = null;
		try
		{
			return await _pipeline.RunAsync<DeviceProbeResult>(
				context,
				async token =>
				{
					try
					{
						DeviceEndpointLease lease = await _opener.OpenAsync(context, endpoint, probe, token).ConfigureAwait(false);
						string? serverIdentity = lease.Info.ServerIdentity;
						await lease.DisposeAsync().ConfigureAwait(false);
						NetTillerLog.ProbeCompleted(_logger, NetTillerTagValues.DeviceType(endpoint.DeviceType), connected: true, NetTillerTelemetryNames.OUTCOME_SUCCESS);
						return new DeviceProbeResult
						{
							Connected = true,
							Host = endpoint.Host,
							Port = endpoint.Port,
							DeviceType = endpoint.DeviceType,
							Protocol = endpoint.Protocol,
							ServerVersion = serverIdentity,
							Duration = _timeProvider.GetElapsedTime(start),
						};
					}
					catch (Exception ex) when (ReferenceEquals(ex, connectFailure) || NetTillerClient.IsProbeFailure(ex))
					{
						probeFailure = ex;
						throw;
					}
				},
				cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (probeFailure is not null && ReferenceEquals(ex, probeFailure))
		{
			NetTillerLog.ProbeCompleted(_logger, NetTillerTagValues.DeviceType(endpoint.DeviceType), connected: false, NetTillerTagValues.OutcomeOf(ex));
			return DeviceProbeResult.Failed(ex, endpoint.Host, endpoint.Port, endpoint.DeviceType, _timeProvider.GetElapsedTime(start), context.FailureSecrets) with { Protocol = endpoint.Protocol };
		}
	}
}
