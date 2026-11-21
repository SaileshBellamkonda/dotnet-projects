// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A <see cref="TransportDouble"/> that can be aborted and that knows what it learned about the device: it counts the aborts and reports the details a test gives it.
/// </summary>
internal sealed class ProbeTransport : TransportDouble, IAbortableTransport, IDeviceConnectionDetailsSource
{
	/// <summary>Gets how many times the transport was aborted.</summary>
	/// <value>The number of calls to <see cref="Abort"/> so far.</value>
	internal int Aborts { get; private set; }

	/// <summary>Gets or sets what the transport reports about the device.</summary>
	/// <value>The details; empty until a test sets them.</value>
	public DeviceConnectionDetails ConnectionDetails { get; set; } = new();

	/// <inheritdoc/>
	public void Abort() => Aborts++;
}
