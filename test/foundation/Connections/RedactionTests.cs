// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections;

/// <summary>Tests that a redaction takes every secret of a connection out of a text.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RedactionTests : IDisposable
{
	private const string ADDRESS = "https://hooks.example.com/api/Zq9TeamSegment/v1/?sig=Zq9%20Query%2FValue";

	private readonly CancellationTokenSource _limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public RedactionTests() => _limit.CancelAfter(TimeSpan.FromSeconds(20));

	public void Dispose() => _limit.Dispose();

	[Theory]
	[InlineData("Zq9 pass+word/1")]
	[InlineData("Zq9%20pass%2Bword%2F1")]
	[InlineData("Zq9%20pass%2bword%2f1")]
	[InlineData("Zq9+pass%2Bword%2F1")]
	[InlineData("Zq9OldPassword")]
	[InlineData("Zq9 signing=key")]
	[InlineData("Zq9%20signing%3Dkey")]
	[InlineData("Zq9OldSigningKey")]
	[InlineData("Zq9ProxyPassword")]
	public async Task Redact_OfAConfiguredSecret_TakesItOut(string secret)
	{
		using ConnectionHost host = Basic();

		IConnectionRedaction redaction = await RedactionAsync(host);

		Assert.Equal("before [redacted] after", redaction.Redact($"before {secret} after"));
	}

	[Theory]
	[InlineData("Zq9 pass+word/1")]
	[InlineData("Zq9OldPassword")]
	public async Task Redact_OfTheBasicCredential_TakesItOut(string password)
	{
		using ConnectionHost host = Basic();
		string credential = Convert.ToBase64String(Encoding.UTF8.GetBytes("alice:" + password));

		IConnectionRedaction redaction = await RedactionAsync(host);

		Assert.Equal("Basic [redacted]", redaction.Redact("Basic " + credential));
		Assert.Equal("[redacted]", redaction.Redact(Uri.EscapeDataString(credential)));
	}

	[Theory]
	[InlineData(ADDRESS)]
	[InlineData("/api/Zq9TeamSegment/v1/")]
	[InlineData("Zq9TeamSegment")]
	[InlineData("Zq9%20Query%2FValue")]
	[InlineData("Zq9 Query/Value")]
	[InlineData("https%3A%2F%2Fhooks.example.com%2Fapi%2FZq9TeamSegment%2Fv1%2F%3Fsig%3DZq9%2520Query%252FValue")]
	public async Task Redact_OfAPartOfASecretAddress_TakesItOut(string part)
	{
		using ConnectionHost host = Basic();

		IConnectionRedaction redaction = await RedactionAsync(host);

		Assert.Equal("at [redacted].", redaction.Redact($"at {part}."));
	}

	// A short segment is a common word, and a path of one slash is in nearly every text.
	[Fact]
	public async Task Redact_LeavesWhatIsNoSecretAlone()
	{
		using ConnectionHost host = Basic();
		using ConnectionHost root = Host(("BaseAddress", "secret:config:Vault:Root"), ("Vault:Root", "https://hooks.example.com/"));
		const string TEXT = "alice asked api v1 of http://other.example/x and was told [redacted]";

		IConnectionRedaction redaction = await RedactionAsync(host);
		IConnectionRedaction ofTheRoot = await RedactionAsync(root);

		Assert.Equal(TEXT, redaction.Redact(TEXT));
		Assert.Equal(TEXT, ofTheRoot.Redact(TEXT));
	}

	// Taken out one after the other, the first would leave the end of the second behind.
	[Fact]
	public async Task Redact_OfSecretsThatOverlap_LeavesNoPartOfEither()
	{
		using ConnectionHost host = Host(("Auth:Kind", "Bearer"), ("Auth:Token", "abcdefXYZ"), ("Other", "secret:config:Vault:Second"), ("Vault:Second", "XYZuvw"));

		IConnectionRedaction redaction = await RedactionAsync(host);

		Assert.Equal("<[redacted]> <[redacted][redacted]>", redaction.Redact("<abcdefXYZuvw> <XYZuvwabcdefXYZ>"));
	}

	[Theory]
	[InlineData("Header", "X-Api-Key")]
	[InlineData("QueryParameter", "api key")]
	public async Task Redact_OfAnApiKey_TakesItOut(string setting, string name)
	{
		using ConnectionHost host = Host(("Auth:Kind", "ApiKey"), ("Auth:" + setting, name), ("Auth:Key", "Zq9 literal&key"), ("Auth:PreviousKey", "Zq9OldKey"));

		IConnectionRedaction redaction = await RedactionAsync(host);

		Assert.Equal("[redacted] [redacted] [redacted]", redaction.Redact("Zq9 literal&key Zq9%20literal%26key Zq9OldKey"));
	}

	[Fact]
	public async Task Redact_OfAKeyThatTheRequestCarries_TakesItOut()
	{
		using ConnectionHost host = Host(("Auth:Kind", "ApiKey"), ("Auth:QueryParameter", "key"), ("Auth:Key", "Zq9Current"));
		using ConnectionHost bearer = Host(("Auth:Kind", "Bearer"), ("Auth:Token", "Zq9Current"));
		using HttpRequestMessage sent = new(HttpMethod.Get, new Uri("https://crm.example.com/api?x=1&key=Zq9%20Sent"));
		_ = sent.Headers.TryAddWithoutValidation("Authorization", "Bearer Zq9HeaderToken");

		IConnectionRedaction redaction = await RedactionAsync(host, sent);
		IConnectionRedaction ofBearer = await RedactionAsync(bearer, sent);

		Assert.Equal("[redacted] [redacted] [redacted]", redaction.Redact("Zq9 Sent Zq9%20Sent Zq9HeaderToken"));
		Assert.Equal("[redacted]", ofBearer.Redact("Zq9HeaderToken"));
	}

	[Fact]
	public async Task Redact_OfTheAccessToken_TakesItOutWithoutAskingForOne()
	{
		using TokenServer server = new(static (_, number) => TokenServer.Token(number, value: "Zq9Access"));
		using ConnectionHost host = Host(
			("Auth:Kind", "OAuth2"), ("Auth:ClientId", "client"), ("Auth:ClientSecret", "Zq9ClientSecret"), ("Auth:TokenUrl", server.Address.AbsoluteUri),
			("Network:AllowLoopback", "true"));

		IConnectionRedaction before = await RedactionAsync(host);
		Assert.Empty(server.Requests);
		IConnectionAccessTokenProvider tokens = host.Services.GetRequiredService<IConnectionAccessTokenProvider>();
		ConnectionDefinition connection = await host.GetAsync("crm");
		_ = await tokens.GetAsync(connection, null, _limit.Token);
		_ = await tokens.GetAsync(connection, "Zq9Access1", _limit.Token);
		IConnectionRedaction after = await RedactionAsync(host);

		Assert.Equal("[redacted]", before.Redact("Zq9ClientSecret"));
		Assert.Equal("[redacted] [redacted]", after.Redact("Zq9Access1 Zq9Access2"));
		Assert.Equal(2, server.Requests.Count);
	}

	// What an authenticator of the host adds is known only from the request it was added to, which is restored after each attempt.
	[Fact]
	public async Task Redact_OfWhatAnAuthenticatorAddedToTheSentRequest_TakesItOut()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK", "{}"));
		using ConnectionHost host = Host(
			[("Auth:Kind", "signer"), ("BaseAddress", $"http://127.0.0.1:{server.Address.Port}/api/"), ("Network:AllowLoopback", "true")],
			static services => services.AddConnectionAuthenticator<Signer>());
		HttpClient client = await host.Services.GetRequiredService<IConnectionHttpClientProvider>().GetClientAsync("crm", "Step", _limit.Token);
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri("items?page=2", UriKind.Relative));

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);
		IConnectionRedaction redaction = await RedactionAsync(host, request);

		Assert.False(request.Headers.Contains("X-Signature"));
		Assert.Equal(
			"[redacted] [redacted] [redacted] v2 page=2",
			redaction.Redact("Zq9SignatureValue Zq9QuerySignature Zq9SessionToken v2 page=2"));
	}

	[Fact]
	public async Task ToString_OfARedaction_HoldsNoSecret()
	{
		using ConnectionHost host = Basic();

		IConnectionRedaction redaction = await RedactionAsync(host);

		Assert.DoesNotContain("Zq9", redaction.ToString()!, StringComparison.Ordinal);
	}

	// Going on without the value would let it through.
	[Fact]
	public async Task CreateAsync_WithASecretThatCannotBeRead_Fails()
	{
		using ConnectionHost host = Host(("Auth:Kind", "Bearer"), ("Auth:Token", "secret:config:Vault:Missing"));

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => RedactionAsync(host));

		Assert.Equal(ConnectionFailureReason.SecretUnavailable, exception.Reason);
	}

	private static ConnectionHost Basic() => Host(
		("BaseAddress", "secret:config:Vault:Address"),
		("Vault:Address", ADDRESS),
		("Auth:Kind", "Basic"),
		("Auth:UserName", "alice"),
		("Auth:Password", "Zq9 pass+word/1"),
		("Auth:PreviousPassword", "Zq9OldPassword"),
		("Webhook:SigningSecret", "secret:config:Vault:Signing"),
		("Webhook:PreviousSigningSecret", "secret:config:Vault:OldSigning"),
		("Vault:Signing", "Zq9 signing=key"),
		("Vault:OldSigning", "Zq9OldSigningKey"),
		("Network:Proxy", "http://proxy.example.com:8080"),
		("Network:ProxyEnforcesAddressPolicy", "true"),
		("Network:ProxyPassword", "Zq9ProxyPassword"));

	private static ConnectionHost Host(params (string Key, string Value)[] settings) => Host(settings, after: null);

	// A key that starts with "Vault:" is one of the configuration; any other is a setting of the connection.
	private static ConnectionHost Host((string Key, string Value)[] settings, Action<IServiceCollection>? after)
	{
		Dictionary<string, string?> configuration = new(StringComparer.Ordinal) { ["Connections:crm:Type"] = "http" };
		foreach ((string key, string value) in settings)
		{
			configuration[key.StartsWith("Vault:", StringComparison.Ordinal) ? key : "Connections:crm:" + key] = value;
		}

		return new ConnectionHost(configuration, after: after);
	}

	private async Task<IConnectionRedaction> RedactionAsync(ConnectionHost host, HttpRequestMessage? sent = null) =>
		await host.Services.GetRequiredService<IConnectionRedactor>()
			.CreateAsync(await host.GetAsync("crm").ConfigureAwait(false), sent, _limit.Token)
			.ConfigureAwait(false);

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class Signer : IConnectionAuthenticator
	{
		public string Kind => "signer";

		public ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken)
		{
			_ = request.Headers.TryAddWithoutValidation("X-Signature", "Zq9SignatureValue");
			_ = request.Headers.TryAddWithoutValidation("X-Version", "v2");
			_ = request.Headers.TryAddWithoutValidation("Authorization", "Session Zq9SessionToken");
			request.RequestUri = new Uri(request.RequestUri!.AbsoluteUri + "&signature=Zq9QuerySignature");
			return ValueTask.CompletedTask;
		}

		public ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken) =>
			ValueTask.FromResult(false);
	}
}
