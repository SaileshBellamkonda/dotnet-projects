// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;

using GoldBull.Connections.Authentication;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Connections;

/// <summary>Tests the built-in authentication kinds, the registration of another one and the check of the kinds at start.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthenticationTests
{
	private const string ADDRESS = "https://crm.example.com/api/items";

	private const string MARKER = "Zq9Mark";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Authenticate_WithAnApiKeyInAHeader_SendsTheHeaderOnce()
	{
		using ConnectionHost host = Host(("Kind", "ApiKey"), ("Header", "X-Api-Key"), ("Key", "secret:config:Vault:Key"));
		using HttpRequestMessage request = new(HttpMethod.Get, ADDRESS);
		_ = request.Headers.TryAddWithoutValidation("X-Api-Key", "of-the-caller");

		await AuthenticateAsync(host, request);
		await AuthenticateAsync(host, request);

		Assert.Equal(["from-the-vault"], request.Headers.GetValues("X-Api-Key"));
		Assert.Equal(ADDRESS, request.RequestUri!.AbsoluteUri);
	}

	// Every attempt is authenticated, the same message again included, so the parameter is replaced and never repeated.
	[Theory]
	[InlineData("https://crm.example.com/api/items", "https://crm.example.com/api/items?api%20key=a%26b%3Dc%23")]
	[InlineData("https://crm.example.com/api/items?x=1&api%20key=of-the-caller&y=a%2Fb", "https://crm.example.com/api/items?x=1&y=a%2Fb&api%20key=a%26b%3Dc%23")]
	[InlineData("https://crm.example.com/api/a%2Fb?", "https://crm.example.com/api/a%2Fb?api%20key=a%26b%3Dc%23")]
	public async Task Authenticate_WithAnApiKeyInTheQuery_PutsTheEscapedKeyThereOnce(string address, string expected)
	{
		using ConnectionHost host = Host(("Kind", "ApiKey"), ("QueryParameter", "api key"), ("Key", "a&b=c#"));
		using HttpRequestMessage request = new(HttpMethod.Get, address);

		await AuthenticateAsync(host, request);
		await AuthenticateAsync(host, request);

		Assert.Equal(expected, request.RequestUri!.AbsoluteUri);
		Assert.Empty(request.Headers);
	}

	[Theory]
	[InlineData(null, null)]
	[InlineData("X-Api-Key", "key")]
	[InlineData("Bad Name", null)]
	[InlineData("Content-Type", null)]
	public async Task Authenticate_WithNoUsableApiKeyPlace_Fails(string? header, string? queryParameter)
	{
		using ConnectionHost host = Host(("Kind", "ApiKey"), ("Header", header), ("QueryParameter", queryParameter), ("Key", MARKER));
		using HttpRequestMessage request = new(HttpMethod.Get, ADDRESS);

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => AuthenticateAsync(host, request));

		Assert.Contains("crm", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, exception.ToString(), StringComparison.Ordinal);
		Assert.Empty(request.Headers);
	}

	[Theory]
	[InlineData("alice", "open sesame", "alice:open sesame")]
	[InlineData("", "key-as-password", ":key-as-password")]
	[InlineData(null, "key-as-password", ":key-as-password")]
	[InlineData("key-as-user", null, "key-as-user:")]
	[InlineData("zoë", "pässword", "zoë:pässword")]
	public async Task Authenticate_WithBasic_SendsTheCredentials(string? userName, string? password, string expected)
	{
		using ConnectionHost host = Host(("Kind", "Basic"), ("UserName", userName), ("Password", password));
		using HttpRequestMessage request = new(HttpMethod.Get, ADDRESS);

		await AuthenticateAsync(host, request);

		Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(expected)), Authorization(request));
	}

	// A token with a space is no valid header value to the parser of .NET, whose exception would print it.
	[Theory]
	[InlineData("abc.def")]
	[InlineData("Zq9Mark with spaces")]
	public async Task Authenticate_WithBearer_SendsTheTokenAsItIs(string token)
	{
		using ConnectionHost host = Host(("Kind", "bearer"), ("Token", token));
		using HttpRequestMessage request = new(HttpMethod.Get, ADDRESS);
		_ = request.Headers.TryAddWithoutValidation("Authorization", "Bearer of-the-caller");

		await AuthenticateAsync(host, request);

		Assert.Equal("Bearer " + token, Authorization(request));
	}

	[Theory]
	[InlineData("Bearer", "Token", null)]
	[InlineData("Bearer", "Token", "")]
	[InlineData("ApiKey", "Key", null)]
	[InlineData("Basic", "UserName", null)]
	public async Task Authenticate_WithoutTheSecret_Fails(string kind, string setting, string? value)
	{
		using ConnectionHost host = Host(("Kind", kind), ("Header", "X-Api-Key"), (setting, value));
		using HttpRequestMessage request = new(HttpMethod.Get, ADDRESS);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => AuthenticateAsync(host, request));

		Assert.Equal(ConnectionFailureReason.SecretUnavailable, exception.Reason);
		Assert.Empty(request.Headers);
	}

	public static TheoryData<string, string, string> LineBreakingSecrets()
	{
		TheoryData<string, string, string> cases = [];
		foreach ((string kind, string setting) in ((string, string)[])
			[("ApiKey", "Key"), ("Basic", "Password"), ("Basic", "UserName"), ("Bearer", "Token"), ("OAuth2", "ClientSecret"), ("OAuth2", "ClientId"), ("OAuth2", "RefreshToken")])
		{
			foreach (string secret in (string[])[MARKER + "\r\nX-Injected: 1", MARKER + "\n", "\r" + MARKER, MARKER + "\0"])
			{
				cases.Add(kind, setting, secret);
			}
		}

		return cases;
	}

	[Theory]
	[MemberData(nameof(LineBreakingSecrets))]
	public async Task Authenticate_WithASecretThatBreaksALine_FailsBeforeItIsUsed(string kind, string setting, string secret)
	{
		using TokenServer server = new();
		using CapturingLoggers logs = new();
		Dictionary<string, string?> auth = new(StringComparer.Ordinal)
		{
			["Kind"] = kind,
			["Header"] = "X-Api-Key",
			["Password"] = "password",
			["Token"] = "token",
			["TokenUrl"] = server.Address.AbsoluteUri,
			["ClientId"] = "client",
			["ClientSecret"] = "secret",
			[setting] = secret,
		};
		using ConnectionHost host = Host(auth, loggers: logs);
		using HttpRequestMessage request = new(HttpMethod.Get, ADDRESS);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => AuthenticateAsync(host, request));

		Assert.Equal(ConnectionFailureReason.SecretUnavailable, exception.Reason);
		Assert.DoesNotContain(MARKER, exception.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(logs.Entries, static entry => entry.Contains(MARKER, StringComparison.Ordinal));
		Assert.Empty(request.Headers);
		Assert.Equal(ADDRESS, request.RequestUri!.AbsoluteUri);
		Assert.Empty(server.Requests);
	}

	// A file secret loses its trailing line end; the other two keep what they hold, so an authenticator has to refuse it.
	[Theory]
	[InlineData("env")]
	[InlineData("config")]
	public async Task Authenticate_WithAReferenceThatEndsInALineBreak_Fails(string scheme)
	{
		string variable = "CONNECTIONS_TEST_" + Guid.NewGuid().ToString("N");
		Environment.SetEnvironmentVariable(variable, MARKER + "\n");
		try
		{
			using ConnectionHost host = Host(("Kind", "Bearer"), ("Token", scheme == "env" ? "secret:env:" + variable : "secret:config:Vault:Broken"));
			using HttpRequestMessage request = new(HttpMethod.Get, ADDRESS);

			ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => AuthenticateAsync(host, request));

			Assert.Equal(ConnectionFailureReason.SecretUnavailable, exception.Reason);
			Assert.DoesNotContain(MARKER, exception.ToString(), StringComparison.Ordinal);
			Assert.Empty(request.Headers);
		}
		finally
		{
			Environment.SetEnvironmentVariable(variable, value: null);
		}
	}

	[Fact]
	public async Task For_AConnectionWithoutAKind_GivesNoAuthenticator()
	{
		using ConnectionHost host = Host();

		Assert.Null(Authenticators(host).For(await host.GetAsync("crm")));
	}

	// A source of the host's own is not read at start, so its connections are judged when they are used.
	[Fact]
	public void For_AnUnknownKind_Throws()
	{
		using ConnectionHost host = Host();
		ConnectionDefinition connection = new() { Name = "crm", Type = "http", Settings = new Dictionary<string, string> { ["Auth:Kind"] = "Ntlm" } };

		ConnectionException exception = Assert.Throws<ConnectionException>(() => Authenticators(host).For(connection));

		Assert.Equal(ConnectionFailureReason.UnknownAuthentication, exception.Reason);
	}

	[Fact]
	public async Task AddConnectionAuthenticator_OfANewKind_AuthenticatesItsConnections()
	{
		using ConnectionHost host = Host([new("Kind", "custom")], after: static services => services.AddConnectionAuthenticator<CustomAuthenticator>());
		using HttpRequestMessage request = new(HttpMethod.Get, ADDRESS);

		await AuthenticateAsync(host, request);

		Assert.Equal("Custom crm", Authorization(request));
		host.Services.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public async Task AddConnectionAuthenticator_OfABuiltInKind_ReplacesIt()
	{
		using ConnectionHost host = Host([new("Kind", "Bearer")], after: static services => services.AddConnectionAuthenticator<OwnBearerAuthenticator>());
		using HttpRequestMessage request = new(HttpMethod.Get, ADDRESS);

		await AuthenticateAsync(host, request);

		Assert.Equal("Own crm", Authorization(request));
	}

	[Fact]
	public void For_WithTwoAuthenticatorsOfOneKind_Throws()
	{
		using ConnectionHost host = Host([], after: static services => services
			.AddConnectionAuthenticator<CustomAuthenticator>()
			.AddConnectionAuthenticator<OtherCustomAuthenticator>());

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Authenticators(host));

		Assert.Contains("custom", exception.Message, StringComparison.OrdinalIgnoreCase);
	}

	[Theory]
	[InlineData("Ntlm", "Ntlm")]
	[InlineData("", "(invalid kind)")]
	[InlineData("Zq9Mark is no name", "(invalid kind)")]
	public void Start_WithAnUnknownKind_Fails(string kind, string named)
	{
		using ConnectionHost host = Host(("Kind", kind));

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(host.Services.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("'crm'", exception.Message, StringComparison.Ordinal);
		Assert.Contains($"'{named}'", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("ApiKey")]
	[InlineData("basic")]
	[InlineData("BEARER")]
	[InlineData("OAuth2")]
	[InlineData(null)]
	public void Start_WithABuiltInKindOrNone_Passes(string? kind)
	{
		using ConnectionHost host = Host(("Kind", kind));

		host.Services.GetRequiredService<IStartupValidator>().Validate();
	}

	private static ConnectionHost Host(params (string Key, string? Value)[] auth) =>
		Host([.. auth.Select(static setting => new KeyValuePair<string, string?>(setting.Key, setting.Value))]);

	private static ConnectionHost Host(
		IEnumerable<KeyValuePair<string, string?>> auth, Action<IServiceCollection>? after = null, CapturingLoggers? loggers = null)
	{
		Dictionary<string, string?> settings = new(StringComparer.Ordinal)
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:Network:AllowLoopback"] = "true",
			["Vault:Key"] = "from-the-vault",
			["Vault:Broken"] = MARKER + "\n",
		};
		foreach ((string key, string? value) in auth)
		{
			if (value is not null)
			{
				settings["Connections:crm:Auth:" + key] = value;
			}
		}

		return new ConnectionHost(settings, loggers is null ? null : loggers.AddTo, after);
	}

	private static ConnectionAuthenticators Authenticators(ConnectionHost host) => host.Services.GetRequiredService<ConnectionAuthenticators>();

	private static async Task AuthenticateAsync(ConnectionHost host, HttpRequestMessage request)
	{
		ConnectionDefinition connection = await host.GetAsync("crm").ConfigureAwait(false);
		IConnectionAuthenticator? authenticator = Authenticators(host).For(connection);
		Assert.NotNull(authenticator);
		await authenticator.AuthenticateAsync(request, connection, Ct).ConfigureAwait(false);
	}

	private static string Authorization(HttpRequestMessage request) => Assert.Single(request.Headers.NonValidated["Authorization"]);

	private class CustomAuthenticator : IConnectionAuthenticator
	{
		public virtual string Kind => "Custom";

		public ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken)
		{
			_ = request.Headers.TryAddWithoutValidation("Authorization", $"{(Kind == "Bearer" ? "Own" : "Custom")} {connection.Name}");
			return ValueTask.CompletedTask;
		}

		public ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken) =>
			ValueTask.FromResult(false);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class OtherCustomAuthenticator : CustomAuthenticator
	{
		public override string Kind => "custom";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class OwnBearerAuthenticator : CustomAuthenticator
	{
		public override string Kind => "Bearer";
	}
}
