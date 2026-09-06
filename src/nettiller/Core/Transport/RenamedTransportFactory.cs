// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Registers a transport factory under a name other than its own.
/// </summary>
/// <remarks>
/// <para>
/// <c>UseCustomProtocol(owner, descriptor, factory)</c> lets a host register one factory under the name of the protocol of the descriptor: a test double that stands in for the SSH transport, or a third-party transport under its own name. The
/// wrapper changes only <see cref="Name"/>; everything else is the wrapped factory.
/// </para>
/// </remarks>
/// <param name="name">The name to register the factory under.</param>
/// <param name="inner">The factory that opens the connections.</param>
internal sealed class RenamedTransportFactory(string name, IDeviceTransportFactory inner) : IDeviceTransportFactory
{
	/// <inheritdoc/>
	public string Name { get; } = name;

	/// <inheritdoc/>
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) =>
		inner.CreateAsync(request, cancellationToken);
}
