// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// A <see cref="DeviceCapabilityContext"/> over a transport, for a harness to hand to a provider: the lease of a test, without an engine.
/// </summary>
/// <remarks>It knows no other facility: <see cref="GetCapabilityAsync{TCapability}"/> always answers <see langword="null"/>.</remarks>
/// <param name="transport">The transport of the lease.</param>
/// <param name="descriptor">The description of the session protocol that opened the lease.</param>
/// <param name="deviceType">The device type of the lease.</param>
public sealed class ContractCapabilityContext(IDeviceTransport transport, TransportDescriptor descriptor, string deviceType = "linux") : DeviceCapabilityContext
{
	/// <summary>Initializes a new instance of the <see cref="ContractCapabilityContext"/> class for a lease over the SSH protocol and the <c>linux</c> device type.</summary>
	/// <param name="transport">The transport of the lease.</param>
	public ContractCapabilityContext(IDeviceTransport transport)
		: this(transport, ContractProtocols.SshLike)
	{
	}

	/// <inheritdoc/>
	public override string DeviceType { get; } = deviceType;

	/// <inheritdoc/>
	public override TransportDescriptor Transport { get; } = descriptor ?? throw new ArgumentNullException(nameof(descriptor));

	/// <inheritdoc/>
	public override IDeviceTransport DeviceTransport { get; } = transport ?? throw new ArgumentNullException(nameof(transport));

	/// <inheritdoc/>
	public override ValueTask<TCapability?> GetCapabilityAsync<TCapability>(CancellationToken cancellationToken = default)
		where TCapability : class => ValueTask.FromResult<TCapability?>(null);
}
