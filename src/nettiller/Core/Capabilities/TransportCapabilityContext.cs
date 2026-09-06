// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// What a capability provider may know about a connection that has a transport and no session.
/// </summary>
/// <remarks>
/// <para>
/// The file channel of a platform that accepts one channel per connection rides on a connection of its own, which has no shell and therefore no <see cref="DeviceSession"/>. The provider of the transport
/// plugin recognizes its own transport type through <see cref="DeviceCapabilityContext.DeviceTransport"/>, exactly as it does for a session. Another facility cannot be requested through the context:
/// <see cref="GetCapabilityAsync{TCapability}"/> answers <see langword="null"/>.
/// </para>
/// </remarks>
/// <param name="deviceType">The device type of the connection.</param>
/// <param name="protocol">The description of the session protocol that opened the connection.</param>
/// <param name="transport">The transport of the connection.</param>
internal sealed class TransportCapabilityContext(string deviceType, TransportDescriptor protocol, IDeviceTransport transport) : DeviceCapabilityContext
{
	/// <inheritdoc/>
	public override string DeviceType { get; } = deviceType;

	/// <inheritdoc/>
	public override TransportDescriptor Transport { get; } = protocol;

	/// <inheritdoc/>
	public override IDeviceTransport DeviceTransport { get; } = transport;

	/// <inheritdoc/>
	public override ValueTask<TCapability?> GetCapabilityAsync<TCapability>(CancellationToken cancellationToken = default)
		where TCapability : class => ValueTask.FromResult<TCapability?>(null);
}
