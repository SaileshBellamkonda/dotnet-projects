// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf.Kestrel;

/// <summary>
/// Tests of the Kestrel fixture itself, with a plain client, so that what a later test sees of the RESTCONF client is not the fixture's own doing.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "A request and its content belong to the client that sends it.")]
public sealed class RestConfKestrelFixtureTests : IDisposable
{
	private const string JSON = "application/yang-data+json";

	private readonly TestCertificates _certificates = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose() => _certificates.Dispose();

	private static async Task<RestConfKestrelFixture> StartAsync(RestConfKestrelOptions? options = null)
	{
		RestConfKestrelFixture fixture = await RestConfKestrelFixture.StartAsync(options, Token);
		fixture.Server.Data.DefineList("interface", "name");
		fixture.Server.Data.Seed("""{"ex:interfaces":{"interface":[{"name":"eth0/1","mtu":1500}]}}""");
		return fixture;
	}

	private static Uri Address(RestConfKestrelFixture fixture, string path, string scheme = "https") => new($"{scheme}://127.0.0.1:{fixture.Port}{path}");

	/// <summary>
	/// Verifies that the certificate of the fixture names the loopback address and name and lives for a few days.
	/// </summary>
	[Fact]
	public async Task TheCertificate_NamesTheLoopbackForAFewDays()
	{
		await using RestConfKestrelFixture fixture = await StartAsync();

		Assert.True(fixture.Certificate.MatchesHostname("127.0.0.1"));
		Assert.True(fixture.Certificate.MatchesHostname("localhost"));
		Assert.InRange(fixture.Certificate.NotAfter - DateTime.Now, TimeSpan.FromDays(1), TimeSpan.FromDays(7));
	}

	/// <summary>
	/// Verifies that the service answers host-meta and the root, and reads and edits its data, by address and by name.
	/// </summary>
	[Theory]
	[InlineData("127.0.0.1")]
	[InlineData("localhost")]
	public async Task APlainClient_IsServed(string host)
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		using HttpClient client = fixture.CreateClient();
		string origin = $"https://{host}:{fixture.Port}";
		string mtu = "/restconf/data/ex:interfaces/interface=eth0%2F1/mtu";

		Assert.Contains("href=\"/restconf\"", await client.GetStringAsync(new Uri(origin + "/.well-known/host-meta"), Token), StringComparison.Ordinal);
		Assert.Contains("ietf-restconf:restconf", await client.GetStringAsync(new Uri(origin + "/restconf"), Token), StringComparison.Ordinal);
		using StringContent body = new("""{"ex:mtu":9000}""", Encoding.UTF8, JSON);
		using HttpResponseMessage edit = await client.PutAsync(new Uri(origin + mtu), body, Token);
		using HttpResponseMessage read = await client.GetAsync(new Uri(origin + mtu), Token);

		Assert.Equal(HttpStatusCode.NoContent, edit.StatusCode);
		Assert.Equal("""{"ex:mtu":9000}""", await read.Content.ReadAsStringAsync(Token));
		Assert.Equal(JSON, read.Content.Headers.ContentType?.MediaType);
		Assert.NotNull(read.Headers.ETag);
	}

	/// <summary>
	/// Verifies that the requests of one connection are recorded as one connection.
	/// </summary>
	[Fact]
	public async Task AConnection_IsRecordedAsOne()
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		using HttpClient first = fixture.CreateClient();
		using HttpClient second = fixture.CreateClient();

		foreach (HttpClient client in (HttpClient[])[first, first, second])
		{
			_ = await client.GetStringAsync(Address(fixture, "/restconf"), Token);
		}

		int[] connections = [.. fixture.Server.Received.Select(static request => request.Connection)];
		Assert.Equal(connections[0], connections[1]);
		Assert.NotEqual(connections[0], connections[2]);
	}

	/// <summary>
	/// Verifies that the faults of the device reach a client as a status, a redirect and a body of a chosen size.
	/// </summary>
	[Fact]
	public async Task Faults_AreAnsweredOnDemand()
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		using HttpClient client = fixture.CreateClient();
		fixture.Server.Faults.Add(new(RestConfFaultKind.Status, 503));
		fixture.Server.Faults.Add(new(RestConfFaultKind.Redirect, 307, "https://127.0.0.1:1/elsewhere"));
		fixture.Server.Faults.Add(new(RestConfFaultKind.BodyOfLength, 3_000_000));

		using HttpResponseMessage refused = await client.GetAsync(Address(fixture, "/restconf"), Token);
		using HttpResponseMessage moved = await client.GetAsync(Address(fixture, "/restconf"), Token);
		using HttpResponseMessage large = await client.GetAsync(Address(fixture, "/restconf"), Token);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
		Assert.NotNull(refused.Headers.RetryAfter);
		Assert.Equal(HttpStatusCode.TemporaryRedirect, moved.StatusCode);
		Assert.Equal("https://127.0.0.1:1/elsewhere", moved.Headers.Location?.AbsoluteUri);
		Assert.Equal(3_000_000, (await large.Content.ReadAsByteArrayAsync(Token)).Length);
	}

	/// <summary>
	/// Verifies that a connection that fails, and a body that is cut, are failures of the request.
	/// </summary>
	[Theory]
	[InlineData(nameof(RestConfFaultKind.ConnectionFailure))]
	[InlineData(nameof(RestConfFaultKind.CutBody))]
	public async Task ABrokenAnswer_IsAFailure(string kind)
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		using HttpClient client = fixture.CreateClient();
		fixture.Server.Faults.Add(new(Enum.Parse<RestConfFaultKind>(kind)));

		_ = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync(Address(fixture, "/restconf"), Token));
	}

	/// <summary>
	/// Verifies that a slow body holds the client back, and that the fixture stops within its bound while it is being sent.
	/// </summary>
	[Fact]
	public async Task ASlowBody_DoesNotHoldTheDisposalBack()
	{
		RestConfKestrelFixture fixture = await StartAsync();
		using HttpClient client = fixture.CreateClient();
		fixture.Server.Faults.Add(new(RestConfFaultKind.SlowBody) { Delay = TimeSpan.FromMinutes(10) });

		using HttpResponseMessage response = await client.GetAsync(Address(fixture, "/restconf"), HttpCompletionOption.ResponseHeadersRead, Token);
		Task<string> body = response.Content.ReadAsStringAsync(Token);
		Assert.False(body.IsCompleted);

		await fixture.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20), Token);

		// The body must end by itself: the timeout of this wait is not an end of the body.
		Exception? ended = await Record.ExceptionAsync(() => body.WaitAsync(TimeSpan.FromSeconds(20), Token));
		Assert.True(ended is HttpRequestException or IOException or OperationCanceledException, $"The body ended with {ended?.GetType().Name ?? "no exception"}.");
	}

	/// <summary>
	/// Verifies that a client that does not know the certificate is not served.
	/// </summary>
	[Fact]
	public async Task AStranger_DoesNotTrustTheCertificate()
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		using HttpClient client = new();

		HttpRequestException failure = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync(Address(fixture, "/restconf"), Token));

		Assert.Equal(HttpRequestError.SecureConnectionError, failure.HttpRequestError);
		Assert.Empty(fixture.Server.Received);
	}

	/// <summary>
	/// Verifies that a listener that requires a client certificate serves only a client that presents one, and records it.
	/// </summary>
	[Fact]
	public async Task AClientCertificate_IsRequired()
	{
		await using RestConfKestrelFixture fixture = await StartAsync(new() { RequireClientCertificate = true });
		X509Certificate2 certificate = _certificates.Client("netops");
		using HttpClient without = fixture.CreateClient();
		using HttpClient with = fixture.CreateClient(certificate);

		_ = await Assert.ThrowsAsync<HttpRequestException>(() => without.GetStringAsync(Address(fixture, "/restconf"), Token));
		_ = await with.GetStringAsync(Address(fixture, "/restconf"), Token);

		Assert.Equal([certificate.Thumbprint], fixture.ClientCertificates);
	}

	/// <summary>
	/// Verifies that a listener of one TLS version serves that version and refuses the other.
	/// </summary>
	[Theory]
	[InlineData(SslProtocols.Tls12, SslProtocols.Tls13)]
	[InlineData(SslProtocols.Tls13, SslProtocols.Tls12)]
	[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "The test is about the version.")]
	public async Task ATlsVersion_CanBeFixed(SslProtocols spoken, SslProtocols refused)
	{
		await using RestConfKestrelFixture fixture = await StartAsync(new() { Protocols = spoken });
		using HttpClient matching = fixture.CreateClient(protocols: spoken);
		using HttpClient other = fixture.CreateClient(protocols: refused);

		_ = await matching.GetStringAsync(Address(fixture, "/restconf"), Token);

		_ = await Assert.ThrowsAsync<HttpRequestException>(() => other.GetStringAsync(Address(fixture, "/restconf"), Token));
	}

	/// <summary>
	/// Verifies that an HTTP-only listener serves clear text and no TLS.
	/// </summary>
	[Fact]
	public async Task APlainListener_HasNoTls()
	{
		await using RestConfKestrelFixture fixture = await StartAsync(new() { PlainHttp = true });
		using HttpClient client = fixture.CreateClient();

		_ = await client.GetStringAsync(Address(fixture, "/restconf", "http"), Token);
		_ = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync(Address(fixture, "/restconf"), Token));

		_ = Assert.Single(fixture.Server.Received);
	}

	/// <summary>
	/// Verifies that nothing listens once the fixture is disposed, and that it can be disposed again.
	/// </summary>
	[Fact]
	public async Task ADisposedFixture_NoLongerListens()
	{
		RestConfKestrelFixture fixture = await StartAsync();
		int port = fixture.Port;

		await fixture.DisposeAsync();
		await fixture.DisposeAsync();

		using TcpClient client = new();
		_ = await Assert.ThrowsAnyAsync<SocketException>(() => client.ConnectAsync(IPAddress.Loopback, port, Token).AsTask());
	}
}
