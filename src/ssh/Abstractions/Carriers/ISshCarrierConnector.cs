// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Carriers;

/// <summary>
/// Opens carriers to servers.
/// </summary>
/// <remarks>
/// <para>
/// Connectors compose: one that adds a layer, such as a proxy or TLS, is given the connector under it and calls it for
/// the bytes it works on. The layers are then set up from the outermost inwards. When a layer fails, the connect fails;
/// a connector never goes around a layer to reach the server directly.
/// </para>
/// <para>
/// An instance is safe to use from several threads at once, and each call opens its own carrier.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshCarrierConnector
{
	/// <summary>Opens a carrier to a server.</summary>
	/// <param name="target">
	/// The server: a <see cref="DnsEndPoint"/> for a host name and port, an <see cref="IPEndPoint"/> for an address, or
	/// another kind the connector knows, such as a local socket. A connector that is configured with its own address,
	/// such as a URL or a proxy, still reaches this server through it.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Time limits on the connect
	/// arrive through it.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the carrier, which the caller owns. When the call fails or is
	/// cancelled, nothing it opened stays open.
	/// </returns>
	/// <exception cref="SshCarrierException">
	/// Thrown when a layer fails, also because it cannot reach a target of this kind; it names the layer.
	/// </exception>
	ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default);
}
