// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// The API and the host in the WebAssembly render mode behind a real sign-in, for the cases that need a user who is restricted:
/// the development sign-in cannot produce one, as it sends no credential and works only against an API without authorization.
/// </summary>
/// <remarks>
/// <para>
/// Three hosts run on real ports and are wired as <c>WasmOidcBrowserTests</c> wires them: a local identity provider whose access
/// tokens carry the chosen hub claim, a secured API that validates them against the provider's key, and the host, served over
/// https because its sign-in cookies are secure; the browser's calls go through the host's forwarder, which adds the user's token. Their configuration is process-wide, as everywhere in this project: use it
/// only in a test of <c>WasmSeleniumCollection</c>, and dispose it, which stops all three and gives the variables back.
/// </para>
/// </remarks>
internal sealed class WasmWorkflowOidcHost : IAsyncDisposable
{
	private const string ISSUER = "https://local-test-idp";
	private const string AUDIENCE = "workflow-api-tests";
	private const string REDIRECT_URI = "https://localhost/signin-oidc";

	/// <summary>What a user may do besides listing the hubs, which the default scope adds: read instances.</summary>
	public const string BASE_SCOPE = "openid profile workflow.discovery.read workflow.workflows.list workflow.workflows.read workflow.logs.read";

	private readonly RSA _rsa;
	private readonly LocalTestIdentityProvider _identityProvider;
	private readonly WorkflowApiFactory _api;
	private readonly WorkflowServerFactory _server;
	private readonly string _scope;

	private WasmWorkflowOidcHost(RSA rsa, LocalTestIdentityProvider identityProvider, WorkflowApiFactory api, WorkflowServerFactory server, Uri authority, Uri apiBaseAddress, string scope)
	{
		_rsa = rsa;
		_identityProvider = identityProvider;
		_api = api;
		_server = server;
		Authority = authority;
		ApiBaseAddress = apiBaseAddress;
		_scope = scope;
	}

	/// <summary>Gets the address of the host.</summary>
	public Uri BaseAddress => _server.ClientOptions.BaseAddress;

	/// <summary>Gets the address of the identity provider.</summary>
	public Uri Authority { get; }

	/// <summary>Gets the address of the secured API the host calls.</summary>
	public Uri ApiBaseAddress { get; }

	/// <summary>Gets the requests the API received, as <c>METHOD /path</c>, in order of arrival.</summary>
	public IReadOnlyList<string> ApiRequests => _api.RequestLog;

	/// <summary>Starts the identity provider, the API and the host.</summary>
	/// <param name="store">The store behind the API.</param>
	/// <param name="client">The client behind the API.</param>
	/// <param name="extraHubs">Further hubs the API serves beside <c>default</c>, each with its own fakes, or <see langword="null"/> for none.</param>
	/// <param name="hubClaim">
	/// The <c>workflow_hub</c> claim of every access token, as the hubs the user may use separated by spaces, or <see langword="null"/>
	/// for no claim, which allows every hub. A claim that names no configured hub, such as <c>elsewhere</c>, allows none.
	/// </param>
	/// <param name="scope">The scope the host asks for, or <see langword="null"/> for <see cref="BASE_SCOPE"/> plus <c>workflow.hubs.list</c>; pass one to leave a right out.</param>
	/// <returns>The running hosts.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned host owns what is created here.")]
	public static WasmWorkflowOidcHost Start(FakeWorkflowStore store, FakeWorkflowClient client, IReadOnlyList<WorkflowApiExtraHub>? extraHubs, string? hubClaim, string? scope = null)
	{
		string asked = scope ?? $"{BASE_SCOPE} workflow.hubs.list";
		RSA rsa = RSA.Create(2048);
		RsaSecurityKey signingKey = new(rsa) { KeyId = "wasm-selenium-test-key" };
		LocalTestIdentityProvider identityProvider = new()
		{
			AccessTokenClaims = hubClaim is null ? [] : [new("workflow_hub", hubClaim)],
		};
		WorkflowApiFactory? api = null;
		WorkflowServerFactory? server = null;

		try
		{
			Uri authority = identityProvider.StartOnRealKestrelServer(signingKey, ISSUER, AUDIENCE);

			api = new WorkflowApiFactory(WorkflowApiFactory.WithTaskHubs(WorkflowApiFactory.SecuredSettings(), [.. (extraHubs ?? []).Select(static hub => hub.Name)]));
			Uri apiBaseAddress = api.StartOnRealKestrelServer(store, client, localJwtSigningKey: (signingKey, ISSUER, AUDIENCE), extraHubs: extraHubs);

			server = new WorkflowServerFactory(workflowApiBaseAddress: apiBaseAddress, renderMode: UiRenderMode.WebAssembly, identityProvider: authority, scope: asked);
			server.UseHttpsKestrel();
			server.StartServer();

			return new WasmWorkflowOidcHost(rsa, identityProvider, api, server, authority, apiBaseAddress, asked);
		}
		catch
		{
			// What a start that failed began is stopped, and the variables it set are removed, before the failure goes on.
			server?.Dispose();
			api?.Dispose();
			identityProvider.DisposeAsync().AsTask().GetAwaiter().GetResult();
			rsa.Dispose();
			throw;
		}
	}

	/// <summary>Signs a user in at the identity provider without a browser and returns an access token.</summary>
	/// <param name="refresh"><see langword="true"/> to return the token of a refresh instead of the one of the first sign-in.</param>
	/// <param name="cancellationToken">A token to stop waiting.</param>
	/// <returns>The access token, as the API receives it.</returns>
	public async Task<string> IssueTokenAsync(bool refresh, CancellationToken cancellationToken = default)
	{
		using HttpClientHandler handler = new() { AllowAutoRedirect = false, CheckCertificateRevocationList = true };
		using HttpClient http = new(handler) { BaseAddress = Authority };
		string scope = refresh ? $"{_scope} offline_access" : _scope;
		using HttpResponseMessage authorize = await http
			.GetAsync(new Uri($"/connect/authorize?client_id=c&redirect_uri={Uri.EscapeDataString(REDIRECT_URI)}&response_type=code&scope={Uri.EscapeDataString(scope)}&state=s&nonce=n", UriKind.Relative), cancellationToken)
			.ConfigureAwait(false);
		string code = authorize.Headers.Location!.Query.TrimStart('?').Split('&').Select(static pair => pair.Split('=', 2)).First(static pair => pair[0] == "code")[1];

		(string accessToken, string? refreshToken) = await PostTokenAsync(
			http,
			new Dictionary<string, string>(StringComparer.Ordinal) { ["grant_type"] = "authorization_code", ["code"] = code, ["client_id"] = "c", ["redirect_uri"] = REDIRECT_URI },
			cancellationToken).ConfigureAwait(false);

		if (!refresh)
		{
			return accessToken;
		}

		(string refreshed, _) = await PostTokenAsync(
			http,
			new Dictionary<string, string>(StringComparer.Ordinal) { ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken!, ["client_id"] = "c" },
			cancellationToken).ConfigureAwait(false);

		return refreshed;
	}

	private static async Task<(string AccessToken, string? RefreshToken)> PostTokenAsync(HttpClient http, Dictionary<string, string> form, CancellationToken cancellationToken)
	{
		using FormUrlEncodedContent content = new(form);
		using HttpResponseMessage response = await http.PostAsync(new Uri("/connect/token", UriKind.Relative), content, cancellationToken).ConfigureAwait(false);
		response.EnsureSuccessStatusCode();
		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));

		return (body.RootElement.GetProperty("access_token").GetString()!, body.RootElement.TryGetProperty("refresh_token", out JsonElement refreshToken) ? refreshToken.GetString() : null);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		_server.Dispose();
		_api.Dispose();
		await _identityProvider.DisposeAsync().ConfigureAwait(false);
		_rsa.Dispose();
	}
}
