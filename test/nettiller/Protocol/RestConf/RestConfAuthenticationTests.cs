// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the authentication of the requests (RFC 8040 section 2.5): the credential that the mode picks, the failures that come before a connection, and that no secret shows anywhere.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "Each test awaits its tasks before what they use is disposed.")]
[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "The theory data holds no null.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exchange owns and disposes what authenticates it.")]
public sealed class RestConfAuthenticationTests : IDisposable
{
	private const string HOST = "device.invalid";

	private const string TOKEN = "canary-token.value~1+2/3=";

	private const string PASSWORD = "canary-p\u00e4ssword";

	private const string USER = "netops";

	private static readonly string _basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{USER}:{PASSWORD}"));

	private readonly TestCertificates _certificates = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose() => _certificates.Dispose();

	// The credentials hold what the letters name: c a certificate, t a token, p a user name with a password.
	private DeviceCredentials Credentials(string held)
	{
		X509Certificate2 client = _certificates.Client("netops");
		return new(held.Contains('p', StringComparison.Ordinal) ? USER : null, held.Contains('p', StringComparison.Ordinal) ? PASSWORD : null)
		{
			Token = held.Contains('t', StringComparison.Ordinal) ? TOKEN : null,
			ClientCertificatePem = held.Contains('c', StringComparison.Ordinal) ? client.ExportCertificatePem() : null,
			ClientCertificateKeyPem = held.Contains('c', StringComparison.Ordinal) ? TestCertificates.KeyPem(client) : null,
		};
	}

	private static RestConfContractHarness Harness(RestConfAuthenticationMode mode = RestConfAuthenticationMode.Auto)
	{
		RestConfContractHarness harness = new(options => options.AuthenticationMode = mode);
		harness.Server.Data.Seed("""{"ex:interfaces":{}}""");
		return harness;
	}

	private static Task<RestConfResponse> GetAsync(RestConfContractHarness harness, DeviceCredentials credentials) =>
		harness.Client.GetAsync(harness.Target(HOST) with { Credentials = credentials }, new() { Path = "ex:interfaces" }, Token);

	/// <summary>
	/// Verifies that every request carries the credential that the mode picks: with Auto a certificate before a token before a password, and a certificate in no header.
	/// </summary>
	/// <param name="mode">The mode.</param>
	/// <param name="held">What the credentials hold.</param>
	/// <param name="sent">The scheme that is expected, or <see langword="null"/>.</param>
	[Theory]
	[InlineData(RestConfAuthenticationMode.Auto, "p", "Basic")]
	[InlineData(RestConfAuthenticationMode.Auto, "tp", "Bearer")]
	[InlineData(RestConfAuthenticationMode.Auto, "ctp", null)]
	[InlineData(RestConfAuthenticationMode.Basic, "tp", "Basic")]
	[InlineData(RestConfAuthenticationMode.Bearer, "tp", "Bearer")]
	[InlineData(RestConfAuthenticationMode.Certificate, "ct", null)]
	public async Task TheModePicksTheCredentialOfEveryRequest(RestConfAuthenticationMode mode, string held, string? sent)
	{
		await using RestConfContractHarness harness = Harness(mode);
		DeviceCredentials credentials = Credentials(held);

		_ = await GetAsync(harness, credentials);
		_ = await harness.Client.GetCapabilitiesAsync(harness.Target(HOST) with { Credentials = credentials }, Token);

		string? expected = sent switch { "Basic" => $"Basic {_basic}", "Bearer" => $"Bearer {TOKEN}", _ => null };
		Assert.All(harness.Server.Received, request => Assert.Equal(expected, request.Authorization));
		Assert.NotEmpty(harness.Server.Received);
	}

	/// <summary>
	/// Verifies that a certificate and a key in one PEM block are taken from either member.
	/// </summary>
	/// <param name="inCertificate">Whether the block is the certificate member.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void OnePemBlock_MayHoldTheCertificateAndItsKey(bool inCertificate)
	{
		X509Certificate2 client = _certificates.Client("netops");
		string both = $"{client.ExportCertificatePem()}\n{TestCertificates.KeyPem(client)}";
		DeviceCredentials credentials = new() { ClientCertificatePem = inCertificate ? both : null, ClientCertificateKeyPem = inCertificate ? null : both };

		using RestConfAuthentication authentication = RestConfAuthentication.Create(RestConfAuthenticationMode.Auto, credentials);

		Assert.Equal(client.Thumbprint, authentication.Certificate!.Thumbprint);
		Assert.True(authentication.Certificate.HasPrivateKey);
		Assert.Null(authentication.Authorization);
	}

	/// <summary>
	/// Verifies that a mode whose secret the credentials do not hold fails before the device is connected.
	/// </summary>
	/// <param name="mode">The mode.</param>
	/// <param name="held">What the credentials hold.</param>
	[Theory]
	[InlineData(RestConfAuthenticationMode.Certificate, "tp")]
	[InlineData(RestConfAuthenticationMode.Bearer, "cp")]
	[InlineData(RestConfAuthenticationMode.Basic, "ct")]
	[InlineData(RestConfAuthenticationMode.Auto, "")]
	public async Task AMissingSecret_FailsBeforeConnecting(RestConfAuthenticationMode mode, string held)
	{
		await using RestConfContractHarness harness = Harness(mode);

		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => GetAsync(harness, Credentials(held)));

		Assert.Equal(0, harness.Server.ConnectionsOpened);
		Assert.Empty(harness.Server.Received);
	}

	/// <summary>
	/// Verifies that a credential that cannot be sent fails before the device is connected, with a fixed message that holds none of it.
	/// </summary>
	/// <param name="name">What is wrong.</param>
	[Theory]
	[InlineData("token with a newline")]
	[InlineData("token with a space")]
	[InlineData("token beyond ASCII")]
	[InlineData("user name with a colon")]
	[InlineData("password without a user name")]
	[InlineData("password with a control character")]
	[InlineData("certificate that is no PEM")]
	[InlineData("certificate without a key")]
	public async Task AnUnsendableCredential_FailsBeforeConnecting(string name)
	{
		await using RestConfContractHarness harness = Harness();
		DeviceCredentials credentials = name switch
		{
			"token with a newline" => new() { Token = "canary\n" },
			"token with a space" => new() { Token = "canary canary" },
			"token beyond ASCII" => new() { Token = "canary\u00e4" },
			"user name with a colon" => new("canary:user", "canary"),
			"password without a user name" => new(null, "canary"),
			"password with a control character" => new("canary", "canary\r\n"),
			"certificate that is no PEM" => new() { ClientCertificatePem = "canary", ClientCertificateKeyPem = "canary" },
			_ => new() { ClientCertificatePem = _certificates.Client("canary").ExportCertificatePem() },
		};

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => GetAsync(harness, credentials));

		Assert.DoesNotContain("canary", failure.ToString(), StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
		Assert.Equal(0, harness.Server.ConnectionsOpened);
	}

	/// <summary>
	/// Verifies that no secret, in no form, shows in the failure of a request, in the log or in the audit.
	/// </summary>
	/// <param name="held">What the credentials hold.</param>
	[Theory]
	[InlineData("p")]
	[InlineData("t")]
	public async Task NoSecret_ShowsAnywhere(string held)
	{
		await using RestConfContractHarness harness = Harness();
		DeviceCredentials credentials = Credentials(held);
		List<string> texts = [];
		foreach (RestConfFault fault in new[] { RestConfFault.Status(401), RestConfFault.Status(500), RestConfFault.ConnectionFailure })
		{
			harness.Server.Faults.Add(fault);
			texts.Add((await Record.ExceptionAsync(() => GetAsync(harness, credentials)))!.ToString());
		}

		texts.AddRange(harness.Sinks.LogEntries.Select(static entry => entry.Text));
		texts.AddRange(harness.Sinks.AuditEvents.Select(static auditEvent => auditEvent.ToString()));

		string secret = held == "p" ? PASSWORD : TOKEN;
		Assert.All(texts, text =>
		{
			Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
			Assert.DoesNotContain(_basic, text, StringComparison.Ordinal);
		});
		Assert.Contains(harness.Server.Received, static request => request.Authorization is not null);
	}

	/// <summary>
	/// Verifies that the certificate that Windows loads again holds its key, and that the copy of the PEM texts is disposed.
	/// </summary>
	/// <remarks>Every system loads it, but only Windows can show that the key is in a key file that cannot be exported: elsewhere the flags of the load change nothing.</remarks>
	[Fact]
	public void TheCertificateLoadedAgainForWindows_HoldsItsKey_AndTheFirstCopyIsDisposed()
	{
		X509Certificate2 client = _certificates.Client("netops");
		X509Certificate2 pem = X509Certificate2.CreateFromPem(client.ExportCertificatePem(), TestCertificates.KeyPem(client));

		using X509Certificate2 loaded = RestConfAuthentication.LoadIntoKeyFile(pem);

		Assert.Equal(IntPtr.Zero, pem.Handle);
		Assert.Equal(client.Thumbprint, loaded.Thumbprint);
		Assert.True(loaded.HasPrivateKey);
		AssertKeyFile(loaded);
	}

	/// <summary>
	/// Verifies that the certificate of the handshake comes from a key file on Windows, whose TLS stack cannot use a key that is in memory only.
	/// </summary>
	[Fact]
	public void TheCertificateOfThePemTexts_HasAKeyThatTheSystemCanUse()
	{
		using RestConfAuthentication authentication = RestConfAuthentication.Create(RestConfAuthenticationMode.Certificate, Credentials("c"));

		AssertKeyFile(authentication.Certificate!);
	}

	/// <summary>
	/// Verifies that the client certificate and the rest of its chain arrive, also when the server names issuers that did not sign it.
	/// </summary>
	/// <param name="namesAnotherIssuer">Whether the server names an issuer that is not that of the client.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AClientCertificateOfAChain_ArrivesWithItsIntermediate(bool namesAnotherIssuer)
	{
		// The TLS stack of Windows cannot be made to name the issuers that a server trusts.
		Assert.SkipWhen(namesAnotherIssuer && OperatingSystem.IsWindows(), "Windows sends no list of trusted issuers from a server.");

		X509Certificate2 intermediate = _certificates.Authority("intermediate", _certificates.Authority("root"));
		X509Certificate2 client = _certificates.Server("netops", intermediate, usage: "1.3.6.1.5.5.7.3.2");
		X509Certificate2 server = _certificates.SelfSigned("localhost");
		SslCertificateTrust? trust = namesAnotherIssuer && !OperatingSystem.IsWindows()
			? SslCertificateTrust.CreateForX509Collection([_certificates.Authority("another")], sendTrustInHandshake: true)
			: null;
		string? presented = null;
		List<string> sent = [];
#pragma warning disable CA5359 // The server of the test takes any client certificate, to see which one came.
		SslServerAuthenticationOptions settings = new()
		{
			ServerCertificateContext = SslStreamCertificateContext.Create(server, additionalCertificates: null, offline: true, trust),
			ClientCertificateRequired = true,
			RemoteCertificateValidationCallback = (_, certificate, chain, _) =>
			{
				presented = (certificate as X509Certificate2)?.Thumbprint;
				sent.AddRange(chain?.ChainPolicy.ExtraStore.Select(static one => one.Thumbprint) ?? []);
				return true;
			},
		};
#pragma warning restore CA5359
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		Task answered = AnswerAsync(listener, settings, Token);

		await SendAsync(
			listener, server,
			new() { ClientCertificatePem = $"{client.ExportCertificatePem()}\n{intermediate.ExportCertificatePem()}", ClientCertificateKeyPem = TestCertificates.KeyPem(client) });
		await answered;

		Assert.Equal(client.Thumbprint, presented);
		Assert.Contains(intermediate.Thumbprint, sent);
	}

	/// <summary>
	/// Verifies that the client certificate is presented in the handshake, and that it is disposed with the connection.
	/// </summary>
	[Fact]
	public async Task AClientCertificate_IsPresented_AndDisposedWithTheConnection()
	{
		X509Certificate2 server = _certificates.SelfSigned("localhost");
		X509Certificate2 client = _certificates.Client("netops");
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		Task<string?> presented = AnswerAsync(listener, server, Token);
		RestConfOptions options = new();
		options.Tls.TrustMode = RestConfTrustMode.PinnedOnly;
		options.Tls.ServerCertificatePins.Add(TestCertificates.Pin(server));
		RestConfAuthentication authentication = RestConfAuthentication.Create(
			RestConfAuthenticationMode.Certificate, new() { ClientCertificatePem = client.ExportCertificatePem(), ClientCertificateKeyPem = TestCertificates.KeyPem(client) });
		X509Certificate2 held = authentication.Certificate!;

		using (RestConfHttpExchange exchange = new(options, TimeProvider.System, authentication))
		{
			_ = await exchange.SendAsync(
				new() { Method = HttpMethod.Get, Address = new Uri($"https://localhost:{((IPEndPoint)listener.LocalEndpoint).Port}/restconf"), Headers = RestConfMessage.HeadersOf() }, Token);
		}

		Assert.Equal(client.Thumbprint, await presented);
		Assert.Equal(IntPtr.Zero, held.Handle);
	}

	private static void AssertKeyFile(X509Certificate2 certificate)
	{
		using ECDsa key = certificate.GetECDsaPrivateKey()!;
		if (OperatingSystem.IsWindows())
		{
			CngKey held = Assert.IsAssignableFrom<ECDsaCng>(key).Key;
			Assert.False(held.IsEphemeral);
			Assert.Equal(CngExportPolicies.None, held.ExportPolicy);
		}
	}

	private static async Task SendAsync(TcpListener listener, X509Certificate2 server, DeviceCredentials credentials)
	{
		RestConfOptions options = new();
		options.Tls.TrustMode = RestConfTrustMode.PinnedOnly;
		options.Tls.ServerCertificatePins.Add(TestCertificates.Pin(server));
		using RestConfHttpExchange exchange = new(options, TimeProvider.System, RestConfAuthentication.Create(RestConfAuthenticationMode.Certificate, credentials));
		_ = await exchange.SendAsync(
			new() { Method = HttpMethod.Get, Address = new Uri($"https://localhost:{((IPEndPoint)listener.LocalEndpoint).Port}/restconf"), Headers = RestConfMessage.HeadersOf() }, Token);
	}

	// Takes one request over TLS and answers it without a body.
	private static async Task AnswerAsync(TcpListener listener, SslServerAuthenticationOptions settings, CancellationToken cancellationToken)
	{
		using Socket socket = await listener.AcceptSocketAsync(cancellationToken);
		await using NetworkStream network = new(socket, ownsSocket: false);
		await using SslStream tls = new(network, leaveInnerStreamOpen: true);
		await tls.AuthenticateAsServerAsync(settings, cancellationToken);
		_ = await tls.ReadAtLeastAsync(new byte[4096], 1, cancellationToken: cancellationToken);
		await tls.WriteAsync("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n"u8.ToArray(), cancellationToken);
		await tls.FlushAsync(cancellationToken);
	}

	// Asks for a client certificate and returns the thumbprint of the one that came.
	private static async Task<string?> AnswerAsync(TcpListener listener, X509Certificate2 certificate, CancellationToken cancellationToken)
	{
		using Socket socket = await listener.AcceptSocketAsync(cancellationToken);
		await using NetworkStream network = new(socket, ownsSocket: false);
#pragma warning disable CA5359 // The server of the test takes any client certificate, to see which one came.
		await using SslStream tls = new(network, leaveInnerStreamOpen: true, static (_, _, _, _) => true);
#pragma warning restore CA5359
		await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate, ClientCertificateRequired = true }, cancellationToken);
		_ = await tls.ReadAtLeastAsync(new byte[4096], 1, cancellationToken: cancellationToken);
		await tls.WriteAsync("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n"u8.ToArray(), cancellationToken);
		await tls.FlushAsync(cancellationToken);
		return (tls.RemoteCertificate as X509Certificate2)?.Thumbprint;
	}
}
