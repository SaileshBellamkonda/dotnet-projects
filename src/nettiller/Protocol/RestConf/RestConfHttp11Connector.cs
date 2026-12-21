// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Net.Sockets;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Makes the connection of a client that speaks HTTP/1.1 only, so that its handshake names <c>http/1.1</c> in ALPN.
/// </summary>
/// <remarks>
/// <para><see cref="SocketsHttpHandler"/> offers no protocol for an HTTP/1.1 request, and drops a list that is set on its options. A server can close a connection that names none, as Clixon does by default.</para>
/// <para>It serves a handler without a proxy only. With a proxy the handler calls back for the connection to the proxy, and then speaks SOCKS, or asks for a tunnel, on the stream that it gets; a handshake made here would be
/// one with the proxy.</para>
/// </remarks>
internal static class RestConfHttp11Connector
{
	/// <summary>Connects to the device and makes the TLS handshake with the settings of the handler.</summary>
	/// <param name="context">What the handler connects to, and for which request.</param>
	/// <param name="settings">The TLS settings of the handler.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the secured stream of the connection.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stream that is returned owns the socket, which is disposed when it does not connect.")]
	internal static async ValueTask<Stream> OpenAsync(SocketsHttpConnectionContext context, SslClientAuthenticationOptions settings, CancellationToken cancellationToken)
	{
		Socket socket = new(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
		NetworkStream network;
		try
		{
			await socket.ConnectAsync(context.DnsEndPoint, cancellationToken).ConfigureAwait(false);
			network = new(socket, ownsSocket: true);
		}
		catch
		{
			socket.Dispose();
			throw;
		}

		SslStream secured = new(network);
		try
		{
			// The exchange sends absolute addresses only. The host of the end point keeps the brackets of an IPv6 address, which no certificate has.
			await secured.AuthenticateAsClientAsync(Handshake(settings, context.InitialRequestMessage.RequestUri!.IdnHost), cancellationToken).ConfigureAwait(false);
			return secured;
		}
		catch
		{
			await secured.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Makes the settings of one handshake. Each setting that the handler was given has to be named here, or HTTP/1.1 connections lose it.</summary>
	/// <param name="settings">The TLS settings of the handler: the versions, the chain policy, the certificate of the client and the check of the server.</param>
	/// <param name="host">The host that the certificate of the server has to name.</param>
	/// <returns>The settings, which offer <c>http/1.1</c> in ALPN.</returns>
	internal static SslClientAuthenticationOptions Handshake(SslClientAuthenticationOptions settings, string host) => new()
	{
		TargetHost = host,
		ApplicationProtocols = [SslApplicationProtocol.Http11],
		EnabledSslProtocols = settings.EnabledSslProtocols,
		CertificateChainPolicy = settings.CertificateChainPolicy,
		ClientCertificateContext = settings.ClientCertificateContext,
		RemoteCertificateValidationCallback = settings.RemoteCertificateValidationCallback,
	};
}
