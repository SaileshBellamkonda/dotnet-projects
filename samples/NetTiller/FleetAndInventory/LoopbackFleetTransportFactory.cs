// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.FleetAndInventory;

/// <summary>Connects each call to the in-memory device of the host it names; a host without a device cannot be reached.</summary>
/// <param name="devices">The devices by host name.</param>
internal sealed class LoopbackFleetTransportFactory(IReadOnlyDictionary<string, LoopbackDevice> devices) : IDeviceTransportFactory
{
	/// <inheritdoc/>
	public string Name => SampleTransportFactory.TRANSPORT_NAME;

	/// <inheritdoc/>
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return devices.TryGetValue(request.Host, out LoopbackDevice? device)
			? new SampleTransportFactory(device).CreateAsync(request, cancellationToken)
			: throw new DeviceConnectionException("No route to the device.");
	}
}
