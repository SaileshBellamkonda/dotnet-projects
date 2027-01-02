// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Apps.OpsRotaPlus.Server;

// A local identity provider that signs a browser-like client in to the screens and issues access tokens for the API.
internal sealed class TestSignIn : IAsyncDisposable
{
	public const string ALL_SCOPES = "opsrotaplus.read opsrotaplus.respond opsrotaplus.manage opsrotaplus.admin";

	private const string ISSUER = "https://issuer.example.test";

	private const string AUDIENCE = "opsrotaplus";

	private const string REDIRECT_URI = "https://localhost/signin-oidc";

	private readonly RSA _rsa = RSA.Create(2048);

	private readonly RsaSecurityKey _signingKey;

	private readonly SocketsHttpHandler _handler = new() { AllowAutoRedirect = false };

	public TestSignIn()
	{
		_signingKey = new RsaSecurityKey(_rsa) { KeyId = "opsrotaplus-host-test-key" };
		Authority = Provider.StartOnRealKestrelServer(_signingKey, ISSUER, AUDIENCE);
	}

	public LocalTestIdentityProvider Provider { get; } = new();

	public Uri Authority { get; }

	// What a host needs to sign users in at this provider, asking for the given scopes.
	public void Configure(IDictionary<string, string?> settings, string scopes = ALL_SCOPES)
	{
		settings["Authentication:Oidc:Authority"] = Authority.AbsoluteUri;
		settings["OpsRotaPlusApi:Scopes"] = scopes;
	}

	// The provider speaks plain http and signs with a key of its own, which only a test may accept.
	public void Configure(IServiceCollection services)
	{
		services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, static oidc => oidc.RequireHttpsMetadata = false);
		services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
		{
			jwt.Authority = null;
			jwt.RequireHttpsMetadata = false;
			jwt.Configuration = new OpenIdConnectConfiguration();
			jwt.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(jwt.Configuration);
			jwt.TokenValidationParameters.ValidIssuer = ISSUER;
			jwt.TokenValidationParameters.ValidAudience = AUDIENCE;
			jwt.TokenValidationParameters.IssuerSigningKey = _signingKey;
		});
	}

	// Follows the sign-in as a browser would and returns a client that carries the sign-in cookie and follows no redirect.
	public async Task<HttpClient> SignInAsync(WebApplicationFactory<Program> host)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		HttpClient client = host.CreateClient(new WebApplicationFactoryClientOptions
		{
			BaseAddress = new Uri("https://localhost"),
			AllowAutoRedirect = false,
		});
		using HttpClient provider = ProviderClient();

		using HttpResponseMessage challenge = await client.GetAsync(new Uri("/opsrotaplus", UriKind.Relative), cancellationToken).ConfigureAwait(false);
		Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
		using HttpResponseMessage approval = await provider.GetAsync(challenge.Headers.Location, cancellationToken).ConfigureAwait(false);
		using HttpResponseMessage signedIn = await client.GetAsync(approval.Headers.Location, cancellationToken).ConfigureAwait(false);
		Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);

		return client;
	}

	public async Task<string> TokenAsync(string scopes = ALL_SCOPES)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using HttpClient provider = ProviderClient();
		using HttpResponseMessage approval = await provider
			.GetAsync(new Uri($"/connect/authorize?client_id=c&redirect_uri={Uri.EscapeDataString(REDIRECT_URI)}&response_type=code&scope={Uri.EscapeDataString(scopes)}&state=s&nonce=n", UriKind.Relative), cancellationToken)
			.ConfigureAwait(false);
		string code = approval.Headers.Location!.Query.TrimStart('?').Split('&').Select(static pair => pair.Split('=', 2)).First(static pair => pair[0] == "code")[1];

		using FormUrlEncodedContent form = new(new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["grant_type"] = "authorization_code",
			["code"] = code,
			["client_id"] = "c",
			["redirect_uri"] = REDIRECT_URI,
		});
		using HttpResponseMessage answer = await provider.PostAsync(new Uri("/connect/token", UriKind.Relative), form, cancellationToken).ConfigureAwait(false);
		answer.EnsureSuccessStatusCode();
		using JsonDocument body = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));

		return body.RootElement.GetProperty("access_token").GetString()!;
	}

	public async ValueTask DisposeAsync()
	{
		await Provider.DisposeAsync().ConfigureAwait(false);
		_rsa.Dispose();
		_handler.Dispose();
	}

	private HttpClient ProviderClient() => new(_handler, disposeHandler: false) { BaseAddress = Authority };
}
