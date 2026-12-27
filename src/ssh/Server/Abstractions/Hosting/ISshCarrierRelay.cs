// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>Gives a separated server a carrier that is not a socket of its own listener.</summary>
/// <remarks>
/// <para>
/// A front end, a process of its own such as a web server, uses the relay that connects to the server's feed. The relay
/// that the server registers itself is for carriers made in the server's own process and needs
/// <see cref="Authentication.SshServerOptions.PumpInProcessCarriers"/>. A separated server has no connection to give
/// back, since the connection runs in a network process.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public interface ISshCarrierRelay
{
	/// <summary>Serves a carrier until its connection is over.</summary>
	/// <param name="carrier">The carrier, which the relay owns and disposes, also when it fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the connection is over.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="carrier"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the relay cannot serve carriers here; the reason is named.</exception>
	Task RelayAsync(ISshCarrier carrier, CancellationToken cancellationToken = default);
}
