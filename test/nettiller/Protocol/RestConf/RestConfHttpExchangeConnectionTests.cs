// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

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

		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(() => exchange.SendAsync(Patch(PortOf(listener)), TestContext.Current.CancellationToken));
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

	// Accepts one connection and closes it before the handshake.
	private static async Task CloseAsync(TcpListener listener, CancellationToken cancellationToken)
	{
		using Socket socket = await listener.AcceptSocketAsync(cancellationToken);
		socket.LingerState = new LingerOption(enable: true, seconds: 0);
		socket.Close();
	}

	/// <summary>
	/// Verifies that the verdict on a certificate belongs to the request that saw it: a later handshake that fails is no rejected identity.
	/// </summary>
	[Fact]
	public async Task ARejectedCertificate_IsNotHeldAgainstALaterFailure()
	{
		using TestCertificates certificates = new();
		using TcpListener untrusted = Listen();
		using TcpListener closing = Listen();
		Task first = AnswerAsync(untrusted, certificates.SelfSigned("127.0.0.1"), NO_CONTENT, TestContext.Current.CancellationToken);
		Task second = CloseAsync(closing, TestContext.Current.CancellationToken);
		using RestConfHttpExchange exchange = new(new RestConfOptions(), TimeProvider.System);

		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(() => exchange.SendAsync(Patch(PortOf(untrusted)), TestContext.Current.CancellationToken));
		DeviceConnectionException failure = await Assert.ThrowsAnyAsync<DeviceConnectionException>(() => exchange.SendAsync(Patch(PortOf(closing)), TestContext.Current.CancellationToken));
		_ = await Record.ExceptionAsync(() => first);
		await second;

		Assert.IsNotType<DeviceHostKeyException>(failure);
	}

	/// <summary>
	/// Verifies that a device that presents a certificate that is not trusted fails the detection of its type, which does not turn it into an unknown type.
	/// </summary>
	[Fact]
	public async Task ADetection_OfADeviceWithAnUntrustedCertificate_Fails()
	{
		using TestCertificates certificates = new();
		using TcpListener listener = Listen();
		Task server = AnswerAsync(listener, certificates.SelfSigned("127.0.0.1"), NO_CONTENT, TestContext.Current.CancellationToken);
		await using RestConfContractHarness harness = new(overTcp: true);

		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(() => harness.Client.DetectDeviceTypeAsync(harness.Target("127.0.0.1") with { Port = PortOf(listener) }, TestContext.Current.CancellationToken));
		_ = await Record.ExceptionAsync(() => server);
	}

	private sealed class ThrowingHandler : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
			throw new HttpRequestException(HttpRequestError.ConnectionError, "reset");
	}

	// Answers one request with the given bytes and returns what it read.
	private static async Task<string> AnswerAsync(TcpListener listener, X509Certificate2 certificate, string answer, CancellationToken cancellationToken)
	{
		using Socket socket = await listener.AcceptSocketAsync(cancellationToken);
		await using NetworkStream network = new(socket, ownsSocket: false);
		await using SslStream tls = new(network, leaveInnerStreamOpen: true);
		await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, cancellationToken);
		byte[] buffer = new byte[4096];
		int read = await tls.ReadAtLeastAsync(buffer, 1, cancellationToken: cancellationToken);
		await tls.WriteAsync(Encoding.ASCII.GetBytes(answer), cancellationToken);
		await tls.FlushAsync(cancellationToken);
		return Encoding.ASCII.GetString(buffer, 0, read);
	}

	private const string NO_CONTENT = "HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n";

	/// <summary>
	/// Verifies that a certificate that the platform does not trust is refused as a rejected identity with a fixed message, and that nothing left the client.
	/// </summary>
	[Fact]
	public async Task AnUntrustedCertificate_IsARejectedIdentity()
	{
		using TestCertificates certificates = new();
		using TcpListener listener = Listen();
		Task server = AnswerAsync(listener, certificates.SelfSigned("127.0.0.1"), NO_CONTENT, TestContext.Current.CancellationToken);
		using RestConfHttpExchange exchange = new(new RestConfOptions(), TimeProvider.System);

		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(() => exchange.SendAsync(Patch(PortOf(listener)), TestContext.Current.CancellationToken));
		_ = await Record.ExceptionAsync(() => server);

		Assert.Equal("Server identity not trusted.", failure.Message);
		Assert.Null(failure.InnerException);
		Assert.Null(failure.HostKeyName);
		Assert.Null(failure.PresentedFingerprintSha256);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a pinned certificate is accepted over a real connection.
	/// </summary>
	[Fact]
	public async Task APinnedCertificate_IsAccepted()
	{
		using TestCertificates certificates = new();
		X509Certificate2 certificate = certificates.SelfSigned("127.0.0.1");
		using TcpListener listener = Listen();
		Task<string> server = AnswerAsync(listener, certificate, NO_CONTENT, TestContext.Current.CancellationToken);
		RestConfOptions options = new();
		options.Tls.TrustMode = RestConfTrustMode.PinnedOnly;
		options.Tls.ServerCertificatePins.Add(TestCertificates.Pin(certificate));
		using RestConfHttpExchange exchange = new(options, TimeProvider.System);

		RestConfMessage answer = await exchange.SendAsync(Patch(PortOf(listener)), TestContext.Current.CancellationToken);
		_ = await server;

		Assert.Equal(204, answer.StatusCode);
	}

	/// <summary>
	/// Verifies that a request carries no trace and no baggage header, and that no HTTP span is made: a span names the path of the resource, and the headers are not of the closed set.
	/// </summary>
	[Fact]
	public async Task ARequest_CarriesNoTraceOrBaggageHeaderAndStartsNoHttpSpan()
	{
		List<string> spans = [];

		// The listener hears the whole process, and tests of other classes run beside this one with HTTP requests of their own, so only the spans of this test's trace count. Their trace is not known until the caller starts.
		ActivityTraceId trace = default;
		using ActivityListener activities = new()
		{
			ShouldListenTo = static source => source.Name is "System.Net.Http" or "restconf-test",
			Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStarted = activity =>
			{
				if (activity.TraceId != trace)
				{
					return;
				}

				lock (spans)
				{
					spans.Add(activity.Source.Name);
				}
			},
		};
		ActivitySource.AddActivityListener(activities);
		using TestCertificates certificates = new();
		using TcpListener listener = Listen();
		Task<string> server = AnswerAsync(listener, certificates.SelfSigned("127.0.0.1"), NO_CONTENT, TestContext.Current.CancellationToken);
		using ActivitySource source = new("restconf-test");
		using Activity? caller = source.StartActivity("call");
		trace = caller!.TraceId;
		_ = caller.AddBaggage("tenant", "canary-tenant");
		using RestConfHttpExchange exchange = Trusting();

		_ = await exchange.SendAsync(Patch(PortOf(listener)), TestContext.Current.CancellationToken);
		string request = await server;

		Assert.DoesNotContain("traceparent", request, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("canary-tenant", request, StringComparison.Ordinal);
		lock (spans)
		{
			Assert.DoesNotContain("System.Net.Http", spans);
		}
	}

	/// <summary>
	/// Verifies that the failure of an answer that is no HTTP holds no text of the peer, in the message or in an inner exception.
	/// </summary>
	[Fact]
	public async Task ATransportFailure_HoldsNoTextOfTheDevice()
	{
		using TestCertificates certificates = new();
		using TcpListener listener = Listen();
		Task<string> server = AnswerAsync(listener, certificates.SelfSigned("127.0.0.1"), "HTTP/1.1 200 OK\r\ncanary-header-line\r\n\r\n", TestContext.Current.CancellationToken);
		using RestConfHttpExchange exchange = Trusting();

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => exchange.SendAsync(Patch(PortOf(listener)), TestContext.Current.CancellationToken));
		_ = await server;

		Assert.Null(failure.InnerException);
		Assert.DoesNotContain("canary", failure.ToString(), StringComparison.Ordinal);
	}
}
