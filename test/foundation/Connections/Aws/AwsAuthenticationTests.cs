// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;

using Amazon.Runtime;

using GoldBull.Connections.Aws.Internal;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections.Aws;

/// <summary>
/// The authentication kind AwsSigV4 through the client of a connection. A server on the loopback address checks each signature over the bytes it got,
/// with <see cref="SignatureVerifier"/>, on a first attempt, a retry, a next page and the attempt after an answer 401.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AwsAuthenticationTests
{
	private const string SECRET_KEY = "Zq9MarkSecretKey";

	private const string SESSION = "Zq9MarkSession";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("GET", "things?b=2&a=1&a=0")]
	[InlineData("GET", "a%2Fb/c%20d/~e?q=x+y&r=%26&flag")]
	[InlineData("POST", "things")]
	[InlineData("PUT", "things?x=%C3%A9")]
	public async Task Send_SignsWhatIsSent(string method, string target)
	{
		using LoopbackServer server = new(static (request, _) => Answer(request));
		using ConnectionHost host = Host(server);
		HttpClient client = await ClientAsync(host);
		using HttpRequestMessage request = new(new HttpMethod(method), new Uri(target, UriKind.Relative));
		if (method != "GET")
		{
			request.Content = new StringContent("{\"name\":\"ü\"}", Encoding.UTF8, "application/json");
		}

		request.Headers.Add("x-amz-target", "Service.Action");
		request.Headers.Add("x-amz-meta-list", ["one", "two"]);

		using HttpResponseMessage response = await client.SendAsync(request, Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		string sent = Assert.Single(server.Requests);
		Assert.Contains("x-amz-target", SignedHeaders(sent), StringComparison.Ordinal);
		Assert.Contains("/us-east-1/execute-api/aws4_request", sent, StringComparison.Ordinal);
		Assert.DoesNotContain(request.Headers, static header => header.Key == "Authorization");
	}

	// A caller cannot state a hash, such as UNSIGNED-PAYLOAD, and have the body left out of the signature
	[Fact]
	public async Task Send_WithAHashOfTheCaller_HashesTheBodyItself()
	{
		using LoopbackServer server = new(static (request, _) => Answer(request));
		using ConnectionHost host = Host(server);
		HttpClient client = await ClientAsync(host);
		using HttpRequestMessage request = new(HttpMethod.Post, new Uri("things", UriKind.Relative)) { Content = new StringContent("body") };
		_ = request.Headers.TryAddWithoutValidation("X-Amz-Content-Sha256", "UNSIGNED-PAYLOAD");
		_ = request.Headers.TryAddWithoutValidation("X-Amz-Security-Token", "of-the-caller");

		using HttpResponseMessage response = await client.SendAsync(request, Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		string sent = Assert.Single(server.Requests);
		Assert.DoesNotContain("UNSIGNED", sent, StringComparison.Ordinal);
		Assert.DoesNotContain("of-the-caller", sent, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Send_ARetry_IsSignedAgain()
	{
		using LoopbackServer server = new(static (request, number) =>
			number == 1 ? LoopbackServer.Response("503 Service Unavailable", "", "Retry-After: 0") : Answer(request));
		using ConnectionHost host = Host(server, new SteppingClock(), static () => new BasicAWSCredentials("AKIDEXAMPLE", SECRET_KEY));
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.GetAsync(new Uri("things?page=1", UriKind.Relative), Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(2, server.Requests.Count);
		Assert.All(server.Requests, static request => Assert.True(SignatureVerifier.Verifies(request, SECRET_KEY)));

		// The clock moves at every signature, so a request that kept the first signature would have its time too
		Assert.Equal(2, server.Requests.Select(SignedAt).Distinct().Count());
	}

	[Fact]
	public async Task Send_ANextPage_IsSigned()
	{
		using LoopbackServer server = new(static (request, number) => SignatureVerifier.Verifies(request, SECRET_KEY)
			? LoopbackServer.Response("200 OK", number == 1 ? """{"items":[1],"next":"ab+c/d="}""" : """{"items":[2]}""")
			: LoopbackServer.Response("403 Forbidden"));
		using ConnectionHost host = Host(server);

		PagedResult result = await host.Services.GetRequiredService<IConnectionPager>().ReadAllAsync(
			"aws",
			stepName: null,
			new PagedRequest { Path = "things?q=x", Style = PagingStyle.Cursor, ItemsExpression = "items", NextExpression = "next", ParameterName = "cursor" },
			Ct);

		Assert.Equal(2, result.Items.Count);
	}

	[Fact]
	public async Task Send_AnsweredWithUnauthorized_IsSignedAndSentOnceMore()
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("401 Unauthorized"));
		using ConnectionHost host = Host(server);
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.GetAsync(new Uri("things", UriKind.Relative), Ct);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		Assert.Equal(2, server.Requests.Count);
		Assert.All(server.Requests, static request => Assert.True(SignatureVerifier.Verifies(request, SECRET_KEY)));
	}

	[Fact]
	public async Task Send_WithASessionToken_SignsIt()
	{
		using LoopbackServer server = new(static (request, _) =>
			LoopbackServer.Response(SignatureVerifier.Verifies(request, SECRET_KEY, SESSION) ? "200 OK" : "403 Forbidden"));
		using ConnectionHost host = Host(server, ("SessionToken", "secret:config:Vault:Session"));
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.GetAsync(new Uri("things", UriKind.Relative), Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	public async Task Send_WithTheDefaultCredentials_SignsWithThem()
	{
		using LoopbackServer server = new(static (request, _) => Answer(request));
		using ConnectionHost host = Host(server, ("UseDefaultCredentials", "true"), ("AccessKeyId", null), ("SecretAccessKey", null));
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.GetAsync(new Uri("things", UriKind.Relative), Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	// The default chain is read only when the connection asks for it, and it is not mixed with keys of the connection
	[Theory]
	[InlineData("UseDefaultCredentials", "true", "AccessKeyId", "AKID")]
	[InlineData("UseDefaultCredentials", "yes", "AccessKeyId", null)]
	[InlineData("UseDefaultCredentials", "false", "AccessKeyId", null)]
	[InlineData("AccessKeyId", null, "SecretAccessKey", null)]
	[InlineData("SecretAccessKey", null, "SessionToken", null)]
	[InlineData("Region", null, "SessionToken", null)]
	[InlineData("Service", null, "SessionToken", null)]
	public async Task Send_WithSettingsThatDoNotName_OneSetOfKeys_IsRefusedAndNotSent(string first, string? firstValue, string second, string? secondValue)
	{
		using LoopbackServer server = new(static (request, _) => Answer(request));
		using ConnectionHost host = Host(server, (first, firstValue), (second, secondValue));
		HttpClient client = await ClientAsync(host);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.GetAsync(new Uri("things", UriKind.Relative), Ct));

		Assert.Equal(ConnectionFailureReason.SecretUnavailable, exception.Reason);
		Assert.Empty(server.Requests);
	}

	// The pipeline buffers a body up to 4 MiB; a larger one is refused and never sent unsigned
	[Fact]
	public async Task Send_ABodyAboveTheCapOfThePipeline_IsRefused()
	{
		using LoopbackServer server = new(static (request, _) => Answer(request));
		using ConnectionHost host = Host(server);
		HttpClient client = await ClientAsync(host);
		using ByteArrayContent content = new(new byte[(4 * 1024 * 1024) + 1]);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(
			() => client.PostAsync(new Uri("things", UriKind.Relative), content, Ct));

		Assert.Equal(ConnectionFailureReason.RequestRefused, exception.Reason);
		Assert.Empty(server.Requests);
	}

	[Fact]
	public async Task Send_PutsNoKeyInLogsOrFailures()
	{
		// The third request gets no answer, so that there is a failure to read
		using LoopbackServer server = new(static (_, number) => number switch
		{
			1 => LoopbackServer.Response("401 Unauthorized"),
			2 => LoopbackServer.Response("200 OK"),
			_ => string.Empty,
		});
		using ConnectionHost host = Host(server, ("SessionToken", "secret:config:Vault:Session"));
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.GetAsync(new Uri("things", UriKind.Relative), Ct);
		using StringContent content = new("body");
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => client.PostAsync(new Uri("things", UriKind.Relative), content, Ct));

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Contains(SESSION, server.Requests.First(), StringComparison.Ordinal);
		Assert.DoesNotContain("Zq9Mark", failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("Signature=", failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(host.Logs.Entries, static entry => entry.Contains("Zq9Mark", StringComparison.Ordinal));
		Assert.DoesNotContain(host.Logs.Entries, static entry => entry.Contains("Signature=", StringComparison.Ordinal));
	}

	[Fact]
	public async Task Send_WhenSigningFails_NamesTheConnectionAndNothingElse()
	{
		using LoopbackServer server = new(static (request, _) => Answer(request));
		using ConnectionHost host = Host(server, static () => throw new InvalidOperationException("Zq9Mark"),
			("UseDefaultCredentials", "true"), ("AccessKeyId", null), ("SecretAccessKey", null));
		HttpClient client = await ClientAsync(host);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.GetAsync(new Uri("things", UriKind.Relative), Ct));

		Assert.Contains("aws", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Zq9Mark", exception.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(host.Logs.Entries, static entry => entry.Contains("Zq9Mark", StringComparison.Ordinal));
		Assert.Empty(server.Requests);
	}

	[Fact]
	public void AddAwsConnectionAuthentication_RegistersTheKind()
	{
		using ConnectionHost host = new(
			new Dictionary<string, string?> { ["Connections:aws:Type"] = "http", ["Connections:aws:Auth:Kind"] = "AwsSigV4" },
			static services => services.AddAwsConnectionAuthentication());

		IConnectionAuthenticator registered = Assert.Single(host.Services.GetServices<IConnectionAuthenticator>());

		Assert.Equal("AwsSigV4", registered.Kind);
	}

	private static string Answer(string request) =>
		LoopbackServer.Response(SignatureVerifier.Verifies(request, SECRET_KEY) ? "200 OK" : "403 Forbidden");

	private static string SignedHeaders(string request)
	{
		int start = request.IndexOf("SignedHeaders=", StringComparison.Ordinal);
		return request[start..request.IndexOf(',', start)];
	}

	private static string SignedAt(string request)
	{
		int start = request.IndexOf("X-Amz-Date:", StringComparison.OrdinalIgnoreCase);
		return request[start..request.IndexOf('\r', start)];
	}

	private static ConnectionHost Host(LoopbackServer server, params (string Key, string? Value)[] auth) =>
		Host(server, static () => new BasicAWSCredentials("AKIDEXAMPLE", SECRET_KEY), auth);

	private static ConnectionHost Host(LoopbackServer server, Func<AWSCredentials> chain, params (string Key, string? Value)[] auth) =>
		Host(server, clock: null, chain, auth);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes the host.")]
	private static ConnectionHost Host(LoopbackServer server, TimeProvider? clock, Func<AWSCredentials> chain, params (string Key, string? Value)[] auth)
	{
		Dictionary<string, string?> settings = new()
		{
			["Connections:aws:Type"] = "http",
			["Connections:aws:BaseAddress"] = server.Address.AbsoluteUri,
			["Connections:aws:Network:AllowLoopback"] = "true",
			["Connections:aws:Auth:Kind"] = "AwsSigV4",
			["Connections:aws:Auth:Region"] = "us-east-1",
			["Connections:aws:Auth:Service"] = "execute-api",
			["Connections:aws:Auth:AccessKeyId"] = "AKIDEXAMPLE",
			["Connections:aws:Auth:SecretAccessKey"] = "secret:config:Vault:Secret",
			["Vault:Secret"] = SECRET_KEY,
			["Vault:Session"] = SESSION,
		};
		foreach ((string key, string? value) in auth)
		{
			settings["Connections:aws:Auth:" + key] = value;
		}

		return new ConnectionHost(settings, services =>
			services.AddSingleton<IConnectionAuthenticator>(provider =>
				new AwsSigV4ConnectionAuthenticator(provider.GetRequiredService<IConnectionSecrets>(), clock, chain)));
	}

	private static async Task<HttpClient> ClientAsync(ConnectionHost host) =>
		await host.Services.GetRequiredService<IConnectionHttpClientProvider>().GetClientAsync("aws", stepName: null, Ct).ConfigureAwait(true);

	// One second later at every reading
	private sealed class SteppingClock : TimeProvider
	{
		private DateTimeOffset _now = DateTimeOffset.UtcNow;

		public override DateTimeOffset GetUtcNow() => _now = _now.AddSeconds(1);
	}
}
