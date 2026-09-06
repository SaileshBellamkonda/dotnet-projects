// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// What a capability provider may know about the connection of an open session.
/// </summary>
/// <remarks>
/// <para>
/// A transport package answers for the transport it created: the provider of the SSH package looks at <see cref="DeviceCapabilityContext.DeviceTransport"/>, takes its own transport type, and returns
/// what rides on that connection. Another facility cannot be requested through the context yet: <see cref="GetCapabilityAsync{TCapability}"/> answers <see langword="null"/>, so a provider that needs
/// two facilities reaches the second one through the transport itself.
/// </para>
/// </remarks>
/// <param name="session">The open session whose connection is described.</param>
internal sealed class SessionCapabilityContext(DeviceSession session) : DeviceCapabilityContext
{
	/// <inheritdoc/>
	public override string DeviceType { get; } = session.DeviceType;

	/// <inheritdoc/>
	public override TransportDescriptor Transport { get; } = session.Protocol;

	/// <inheritdoc/>
	public override IDeviceTransport DeviceTransport { get; } = session.Transport;

	/// <inheritdoc/>
	public override ValueTask<TCapability?> GetCapabilityAsync<TCapability>(CancellationToken cancellationToken = default)
		where TCapability : class => ValueTask.FromResult<TCapability?>(null);
}
