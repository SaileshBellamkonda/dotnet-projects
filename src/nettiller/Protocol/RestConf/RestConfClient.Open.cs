// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the resolved endpoint of a lease is experimental

using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.RestConf;

internal sealed partial class RestConfClient
{
	private const string ENCODING_SETTING = "encoding";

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
				throw RestConfErrorMapper.Map(answer, "read of the root resource", connection.MaskWith(), setup: true);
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

	// A target that names no port takes that of the hint of its platform.
	private DeviceTarget WithHintedPort(DeviceTarget target) =>
		target.Port is null && HintOf(DeviceTypeOf(target))?.Port is { } port ? target with { Port = port } : target;

	// A request takes the encoding of the hint where it has none of its own, neither by name nor through a body or the values of its edits.
	private RestConfRequest WithHintedEncoding(Destination destination, RestConfRequest request)
	{
		if (request.Encoding is not null || request.Body is not null || request.Edits?.Any(static edit => edit?.Value is not null) == true)
		{
			return request;
		}

		string? encoding = HintOf(destination.Lease?.Endpoint.DeviceType ?? DeviceTypeOf(destination.Target!))?.Settings.GetValueOrDefault(ENCODING_SETTING);
		return string.Equals(encoding, "xml", StringComparison.OrdinalIgnoreCase) ? request with { Encoding = RestConfEncoding.Xml }
			: string.Equals(encoding, "json", StringComparison.OrdinalIgnoreCase) ? request with { Encoding = RestConfEncoding.Json }
			: request;
	}

	// The device type that the operation runner takes for a target.
	private string? DeviceTypeOf(DeviceTarget target) =>
		string.IsNullOrWhiteSpace(target.DeviceType)
			? services.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(domain ?? Microsoft.Extensions.Options.Options.DefaultName).DeviceType
			: target.DeviceType;

	// What the platform of a registered device type states for RESTCONF, or null.
	private EndpointHint? HintOf(string? deviceType) =>
		!string.IsNullOrWhiteSpace(deviceType)
			&& services.GetRequiredService<DeviceDriverRegistry>().TryGetPlatform(deviceType.Trim(), out PlatformDescriptor? platform)
			&& platform.TryGetExtension(EndpointHintsExtension.KEY, out EndpointHintsExtension? hints)
				? hints.Hints.FirstOrDefault(static hint => hint.Protocol == RestConfOptions.PROTOCOL_KEY)
				: null;

	private readonly record struct Destination(DeviceTarget? Target, DeviceEndpointLease? Lease);
}
