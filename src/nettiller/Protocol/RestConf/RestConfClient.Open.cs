// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.RestConf;

internal sealed partial class RestConfClient
{
	/// <inheritdoc/>
	public Task<DeviceEndpointLease> OpenAsync(DeviceTarget target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		return Runner.OpenEndpointAsync(CreateEndpointRequest(target, describe: true), cancellationToken).AsTask();
	}

	/// <inheritdoc/>
	public Task<DeviceProbeResult> ProbeAsync(DeviceTarget target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		return Runner.ProbeAsync(CreateEndpointRequest(target) with { Connect = ConnectAndReadRootAsync }, cancellationToken).AsTask();
	}

	// Where the root path is configured a connect sends nothing, so a connection test asks for the root resource (RFC 8040 section 3.3).
	private async ValueTask<DeviceEndpointConnection> ConnectAndReadRootAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken)
	{
		DeviceEndpointConnection connected = await ConnectAsync(context, cancellationToken).ConfigureAwait(false);
		RestConfConnection connection = (RestConfConnection)connected.Connection;
		bool answered = false;
		try
		{
			RestConfMessage answer = await connection.SendAsync(
				HttpMethod.Get,
				connection.RootPath,
				new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Accept"] = RestConfMediaTypes.Accept(Options.PreferredEncoding) },
				ReadOnlyMemory<byte>.Empty,
				cancellationToken).ConfigureAwait(false);
			if (answer.StatusCode != 200)
			{
				throw new DeviceProtocolException(string.Create(CultureInfo.InvariantCulture, $"The device answered the read of the root resource with status {answer.StatusCode}."));
			}

			answered = true;
			return connected;
		}
		finally
		{
			if (!answered)
			{
				await connection.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	// A call with a target claims a slot and connects for itself; a call with a lease runs on what the caller holds.
	private ValueTask<DeviceOperationOutcome<T>> RunAsync<T>(
		Destination destination, DeviceOperationSpec spec, Func<DeviceOperationScope, CancellationToken, ValueTask<T>> work, CancellationToken cancellationToken) =>
		destination.Lease is { } lease
			? Runner.RunAsync(lease, spec, work, cancellationToken)
			: Runner.RunAsync(CreateEndpointRequest(destination.Target!), spec, work, cancellationToken);

	private static Destination To(DeviceTarget target)
	{
		ArgumentNullException.ThrowIfNull(target);
		return new(target, Lease: null);
	}

	// The connection tells which client opened it, so a lease of another protocol or of another credential domain is refused before anything is sent.
	private Destination To(DeviceEndpointLease lease)
	{
		ArgumentNullException.ThrowIfNull(lease);
		return lease.Endpoint.Protocol == RestConfOptions.PROTOCOL_KEY && lease.Connection<object>() is RestConfConnection connection && connection.Owner == this
			? new(Target: null, lease)
			: throw new ArgumentException("The lease is not one that this RESTCONF client opened.", nameof(lease));
	}

	private readonly record struct Destination(DeviceTarget? Target, DeviceEndpointLease? Lease);
}
