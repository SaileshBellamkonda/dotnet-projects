// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>
/// Reaches servers through an HTTP proxy with CONNECT.
/// </summary>
/// <remarks>
/// <para>
/// Nothing but the request is sent before a 2xx answer, and bytes that follow the answer's header section are the first
/// the carrier delivers. When the proxy fails, the connect fails: the server is never reached directly.
/// </para>
/// <para>
/// Specification: RFC 9110 section 9.3.6; RFC 9112 sections 2.2, 3.2.3 and 4; RFC 7617 section 2.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshHttpConnectCarrierConnector : ISshCarrierConnector
{
	/// <summary>The name of this layer in <see cref="SshCarrierException.Layer"/>.</summary>
	public const string LAYER_NAME = "http-connect";

	/// <summary>
	/// Initializes a new instance of the <see cref="SshHttpConnectCarrierConnector"/> class.
	/// </summary>
	/// <param name="options">The proxy.</param>
	/// <param name="proxyConnector">What reaches the proxy; <see langword="null"/> connects to it over TCP.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="options"/> is <see langword="null"/>, the user name holds a colon, or the user name or
	/// password holds a control character.
	/// </exception>
	public SshHttpConnectCarrierConnector(SshHttpConnectProxyOptions options, ISshCarrierConnector? proxyConnector = null) => throw new NotImplementedException();

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// A target host with a space or a control character, and port 0, are refused before anything is written.
	/// </para>
	/// </remarks>
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
