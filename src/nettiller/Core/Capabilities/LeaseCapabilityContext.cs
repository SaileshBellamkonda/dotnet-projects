// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// What a capability provider may know about the lease it serves, with the ability to ask the same lease for another facility.
/// </summary>
/// <remarks>
/// <para>
/// A provider receives one context for the facility it is asked about. The context remembers the facilities that are being provided on the way to it, so a request that leads back to one of them is a cycle and
/// is refused at once instead of waiting for itself; any other request is answered by the lease (resolved once, cached, owned and disposed by the lease).
/// </para>
/// </remarks>
/// <param name="owner">The capabilities of the lease.</param>
/// <param name="chain">The facilities being provided on the way to this request, outermost first.</param>
internal sealed class LeaseCapabilityContext(LeaseCapabilities owner, Type[] chain) : DeviceCapabilityContext
{
	/// <inheritdoc/>
	public override string DeviceType => owner.DeviceType;

	/// <inheritdoc/>
	public override TransportDescriptor Transport => owner.Protocol;

	/// <inheritdoc/>
	public override IDeviceTransport DeviceTransport => owner.Transport;

#pragma warning disable GBNP0003 // the resolved endpoint of the context is experimental
	public override ResolvedEndpoint? Endpoint => owner.Endpoint;

	public override ILogger Logger => owner.Logger;

	public override TimeProvider TimeProvider => owner.TimeProvider;
#pragma warning restore GBNP0003

	/// <inheritdoc/>
	public override ValueTask<TCapability?> GetCapabilityAsync<TCapability>(CancellationToken cancellationToken = default)
		where TCapability : class => owner.ResolveAsync<TCapability>(chain, cancellationToken);
}
