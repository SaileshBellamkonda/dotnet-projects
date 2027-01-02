// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Connections.Azure.Internal;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections.Azure;

/// <summary>
/// The authentication kind Azure through the client of a connection. The expectations are those of the authenticator seam: a bearer token on every
/// attempt and one renewed attempt after an answer 401.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureAuthenticationTests
{
	private const string MARKER = "Zq9Mark";

	private const string SCOPE = "https://management.azure.com/.default";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Send_PutsTheTokenOfTheScopeOnTheRequest()
	{
		AzureCredentialSettingsSeen seen = new();
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK"));
		using ConnectionHost host = Host(server, seen);
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.GetAsync(new Uri("things", UriKind.Relative), Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Contains("Authorization: Bearer token-1\r\n", Assert.Single(server.Requests), StringComparison.Ordinal);
		Assert.Equal(SCOPE, Assert.Single(seen.Scopes));
		AzureCredentialSettings made = Assert.Single(seen.Made);
		Assert.Equal((AzureCredentialKind.ClientSecret, "tenant", "client", "from-the-vault"), (made.Kind, made.TenantId, made.ClientId, made.ClientSecret));
	}

	[Fact]
	public async Task Send_ASecondTime_KeepsTheCredential()
	{
		AzureCredentialSettingsSeen seen = new();
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK"));
		using ConnectionHost host = Host(server, seen);
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage first = await client.GetAsync(new Uri("things", UriKind.Relative), Ct);
		using HttpResponseMessage second = await client.GetAsync(new Uri("things", UriKind.Relative), Ct);

		_ = Assert.Single(seen.Made);
	}

	[Fact]
	public async Task Send_AnsweredWithUnauthorized_IsSentOnceMoreWithANewCredential()
	{
		AzureCredentialSettingsSeen seen = new();
		using LoopbackServer server = new(static (_, number) => LoopbackServer.Response(number == 1 ? "401 Unauthorized" : "200 OK"));
		using ConnectionHost host = Host(server, seen);
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.GetAsync(new Uri("things", UriKind.Relative), Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(2, server.Requests.Count);
		Assert.Contains("Authorization: Bearer token-2\r\n", server.Requests.Last(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Send_AlwaysAnsweredWithUnauthorized_IsSentTwiceOnly()
	{
		AzureCredentialSettingsSeen seen = new();
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("401 Unauthorized"));
		using ConnectionHost host = Host(server, seen);
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.GetAsync(new Uri("things", UriKind.Relative), Ct);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		Assert.Equal(2, server.Requests.Count);
	}

	[Theory]
	[InlineData("Scope")]
	[InlineData("Credential")]
	[InlineData("TenantId")]
	[InlineData("ClientId")]
	[InlineData("ClientSecret")]
	public async Task Send_WithoutASettingTheCredentialNeeds_IsRefusedAndNotSent(string missing)
	{
		AzureCredentialSettingsSeen seen = new();
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK"));
		using ConnectionHost host = Host(server, seen, (missing, null));
		HttpClient client = await ClientAsync(host);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.GetAsync(new Uri("things", UriKind.Relative), Ct));

		Assert.Equal(ConnectionFailureReason.SecretUnavailable, exception.Reason);
		Assert.Empty(server.Requests);
	}

	[Theory]
	[InlineData("ManagedIdentity")]
	[InlineData("WorkloadIdentity")]
	public async Task Send_WithAnIdentityOfThePlatform_NeedsNoSecret(string credential)
	{
		AzureCredentialSettingsSeen seen = new();
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK"));
		using ConnectionHost host = Host(server, seen, ("Credential", credential), ("TenantId", null), ("ClientId", null), ("ClientSecret", null));
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.GetAsync(new Uri("things", UriKind.Relative), Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(credential, Assert.Single(seen.Made).Kind.ToString());
	}

	[Fact]
	public async Task Authenticate_AfterASecretChanged_MakesANewCredential()
	{
		AzureCredentialSettingsSeen seen = new();
		AzureConnectionAuthenticator authenticator = new(new FixedSecrets(), seen.Make);
		ConnectionDefinition first = Definition(("Auth:ClientSecret", "one"));
		ConnectionDefinition second = Definition(("Auth:ClientSecret", "two"));
		using HttpRequestMessage request = new(HttpMethod.Get, "https://management.azure.com/things");

		await authenticator.AuthenticateAsync(request, first, Ct);
		await authenticator.AuthenticateAsync(request, first, Ct);
		await authenticator.AuthenticateAsync(request, second, Ct);

		Assert.Equal(["one", "two"], seen.Made.Select(static made => made.ClientSecret));
		Assert.Equal("Bearer token-2", Assert.Single(request.Headers.GetValues("Authorization")));
	}

	// Neither the secret of the connection, nor the token, nor the text of the token service may reach an exception or a log.
	[Fact]
	public async Task Send_WhenNoTokenCanBeGot_NamesTheConnectionAndNothingElse()
	{
		AzureCredentialSettingsSeen seen = new() { Failure = new InvalidOperationException("The service said " + MARKER) };
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK"));
		using ConnectionHost host = Host(server, seen, ("ClientSecret", MARKER));
		HttpClient client = await ClientAsync(host);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.GetAsync(new Uri("things", UriKind.Relative), Ct));

		Assert.Contains("crm", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, exception.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(host.Logs.Entries, static entry => entry.Contains(MARKER, StringComparison.Ordinal));
		Assert.Empty(server.Requests);
	}

	[Fact]
	public async Task Send_PutsNoTokenAndNoSecretInTheLogs()
	{
		AzureCredentialSettingsSeen seen = new() { TokenPrefix = MARKER };
		using LoopbackServer server = new(static (_, number) => LoopbackServer.Response(number == 1 ? "401 Unauthorized" : "200 OK"));
		using ConnectionHost host = Host(server, seen, ("ClientSecret", "Qx7Secret"));
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.GetAsync(new Uri("things", UriKind.Relative), Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Contains(MARKER, server.Requests.Last(), StringComparison.Ordinal);
		Assert.DoesNotContain(host.Logs.Entries, static entry => entry.Contains(MARKER, StringComparison.Ordinal) || entry.Contains("Qx7Secret", StringComparison.Ordinal));
	}

	[Fact]
	public void AddAzureConnectionAuthentication_RegistersTheKind()
	{
		using ConnectionHost host = new(
			new Dictionary<string, string?> { ["Connections:crm:Type"] = "http", ["Connections:crm:Auth:Kind"] = "Azure" },
			static services => services.AddAzureConnectionAuthentication());

		IConnectionAuthenticator registered = Assert.Single(host.Services.GetServices<IConnectionAuthenticator>());

		Assert.Equal("Azure", registered.Kind);
	}

	private static ConnectionDefinition Definition(params (string Key, string Value)[] more)
	{
		Dictionary<string, string> settings = new()
		{
			["Auth:Kind"] = "Azure",
			["Auth:Credential"] = "ClientSecret",
			["Auth:TenantId"] = "tenant",
			["Auth:ClientId"] = "client",
			["Auth:Scope"] = SCOPE,
		};
		foreach ((string key, string value) in more)
		{
			settings[key] = value;
		}

		return new ConnectionDefinition { Name = "crm", Type = "http", Settings = settings };
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes the host.")]
	private static ConnectionHost Host(LoopbackServer server, AzureCredentialSettingsSeen seen, params (string Key, string? Value)[] auth)
	{
		Dictionary<string, string?> settings = new()
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = server.Address.AbsoluteUri,
			["Connections:crm:Network:AllowLoopback"] = "true",
			["Connections:crm:Auth:Kind"] = "Azure",
			["Connections:crm:Auth:Credential"] = "ClientSecret",
			["Connections:crm:Auth:TenantId"] = "tenant",
			["Connections:crm:Auth:ClientId"] = "client",
			["Connections:crm:Auth:ClientSecret"] = "secret:config:Vault:Secret",
			["Connections:crm:Auth:Scope"] = SCOPE,
			["Vault:Secret"] = "from-the-vault",
		};
		foreach ((string key, string? value) in auth)
		{
			settings["Connections:crm:Auth:" + key] = value;
		}

		return new ConnectionHost(settings, services =>
			services.AddSingleton<IConnectionAuthenticator>(provider =>
				new AzureConnectionAuthenticator(provider.GetRequiredService<IConnectionSecrets>(), seen.Make)));
	}

	private static async Task<HttpClient> ClientAsync(ConnectionHost host) =>
		await host.Services.GetRequiredService<IConnectionHttpClientProvider>().GetClientAsync("crm", stepName: null, Ct).ConfigureAwait(true);

	/// <summary>Reads the settings as they are, without references.</summary>
	private sealed class FixedSecrets : IConnectionSecrets
	{
		public ValueTask<string?> ReadAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken) =>
			new(connection.GetOptional(key));

		public ValueTask<IReadOnlyList<string>> ReadRotatingAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken) =>
			throw new NotSupportedException();
	}
}
