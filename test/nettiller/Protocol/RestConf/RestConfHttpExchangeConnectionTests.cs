// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests over real TCP connections on the loopback address of what a failed request says about the device: <see cref="DeviceStateImpact.None"/> only when no request byte can have left.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exchange owns and disposes its handler.")]
[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "Each test awaits its tasks before what they use is disposed.")]
public sealed class RestConfHttpExchangeConnectionTests
{
	private static TcpListener Listen()
	{
		TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		return listener;
	}

	private static int PortOf(TcpListener listener) => ((IPEndPoint)listener.LocalEndpoint).Port;

	private static RestConfMessage Patch(int port) => new()
	{
		Method = HttpMethod.Patch,
		Address = new Uri($"https://127.0.0.1:{port}/restconf/data"),
		Headers = RestConfMessage.HeadersOf(("Content-Type", "application/yang-data+json")),
		Body = "{}"u8.ToArray(),
	};

	// An exchange whose handler accepts the certificate that the test server made.
	private static RestConfHttpExchange Trusting()
	{
		SocketsHttpHandler handler = RestConfHttpExchange.CreateHandler(new RestConfOptions());
#pragma warning disable CA5359 // The server of the test has a certificate of its own, made for this run.
		handler.SslOptions.RemoteCertificateValidationCallback = static (_, _, _, _) => true;
#pragma warning restore CA5359
		return new(handler, new RestConfOptions(), TimeProvider.System);
	}

	private static X509Certificate2 Certificate()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using X509Certificate2 created = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
		return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), password: null);
	}

	// Accepts one connection, reads a request and resets the connection.
	private static async Task ReadAndResetAsync(TcpListener listener, X509Certificate2 certificate, CancellationToken cancellationToken)
	{
		using Socket socket = await listener.AcceptSocketAsync(cancellationToken);
		await using NetworkStream network = new(socket, ownsSocket: false);
		await using SslStream tls = new(network, leaveInnerStreamOpen: true);
		await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, cancellationToken);
		_ = await tls.ReadAtLeastAsync(new byte[4096], 1, cancellationToken: cancellationToken);
		socket.LingerState = new LingerOption(enable: true, seconds: 0);
		socket.Close();
	}

	/// <summary>
	/// Verifies that a peer that reads the request and resets the connection leaves the state of the device unknown.
	/// </summary>
	[Fact]
	public async Task AResetAfterTheRequest_LeavesTheStateUnknown()
	{
		using X509Certificate2 certificate = Certificate();
		using TcpListener listener = Listen();
		Task server = ReadAndResetAsync(listener, certificate, TestContext.Current.CancellationToken);
		using RestConfHttpExchange exchange = Trusting();

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => exchange.SendAsync(Patch(PortOf(listener)), TestContext.Current.CancellationToken));
		await server;

		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a refused connection leaves the device untouched.
	/// </summary>
	[Fact]
	public async Task ARefusedConnection_HasNoImpact()
	{
		int port;
		using (TcpListener listener = Listen())
		{
			port = PortOf(listener);
		}

		using RestConfHttpExchange exchange = new(new RestConfOptions(), TimeProvider.System);

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => exchange.SendAsync(Patch(port), TestContext.Current.CancellationToken));

		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a certificate that is not trusted ends the handshake before any request byte, so the device is untouched.
	/// </summary>
	[Fact]
	public async Task AFailedHandshake_HasNoImpact()
	{
		using X509Certificate2 certificate = Certificate();
		using TcpListener listener = Listen();
		Task server = ReadAndResetAsync(listener, certificate, TestContext.Current.CancellationToken);
		using RestConfHttpExchange exchange = new(new RestConfOptions(), TimeProvider.System);

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => exchange.SendAsync(Patch(PortOf(listener)), TestContext.Current.CancellationToken));
		_ = await Record.ExceptionAsync(() => server);

		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that the error that a handler reports is no proof by itself: an exchange that cannot see its connections claims nothing.
	/// </summary>
	[Fact]
	public async Task AConnectionErrorOfAnotherHandler_LeavesTheStateUnknown()
	{
		using RestConfHttpExchange exchange = new(new ThrowingHandler(), new RestConfOptions(), TimeProvider.System);

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => exchange.SendAsync(Patch(443), TestContext.Current.CancellationToken));

		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
	}

	private sealed class ThrowingHandler : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
			throw new HttpRequestException(HttpRequestError.ConnectionError, "reset");
	}
}
