// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>
/// Reaches servers through a SOCKS5 proxy.
/// </summary>
/// <remarks>
/// <para>
/// A server given by name is sent to the proxy by name, so the proxy resolves it. When the proxy fails, the connect
/// fails: the server is never reached directly.
/// </para>
/// <para>
/// Specification: RFC 1928 sections 3 to 6; RFC 1929 section 2.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshSocks5CarrierConnector : ISshCarrierConnector
{
	/// <summary>The name of this layer in <see cref="SshCarrierException.Layer"/>.</summary>
	public const string LAYER_NAME = "socks5";

	/// <summary>
	/// Initializes a new instance of the <see cref="SshSocks5CarrierConnector"/> class.
	/// </summary>
	/// <param name="options">The proxy.</param>
	/// <param name="proxyConnector">What reaches the proxy; <see langword="null"/> connects to it over TCP.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="options"/> is <see langword="null"/>, or the user name or password does not fit in
	/// 255 octets.
	/// </exception>
	public SshSocks5CarrierConnector(SshSocks5ProxyOptions options, ISshCarrierConnector? proxyConnector = null) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
