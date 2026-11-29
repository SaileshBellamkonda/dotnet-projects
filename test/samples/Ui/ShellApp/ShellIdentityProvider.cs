// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// The local identity provider of the browser tests: it signs in <see cref="ShellAppHost.USER_NAME"/>, and issues a
/// token for a service as well. The sample and the sample workflow API of one test share it.
/// </summary>
internal sealed class ShellIdentityProvider : IAsyncDisposable
{
	/// <summary>The audience of the access tokens.</summary>
	public const string AUDIENCE = "default-api";

	private const string SERVICE_CLIENT_ID = "workflow-worker";
	private const string SERVICE_REDIRECT_URI = "http://localhost/service-callback";

	private readonly RSA _signingKey;

	private ShellIdentityProvider(RSA signingKey, LocalTestIdentityProvider provider, Uri authority)
	{
		_signingKey = signingKey;
		Provider = provider;
		Authority = authority;
	}

	/// <summary>Gets the provider.</summary>
	public LocalTestIdentityProvider Provider { get; }

	/// <summary>Gets the address of the provider.</summary>
	public Uri Authority { get; }

	/// <summary>Starts a provider.</summary>
	/// <returns>The running provider.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned object owns what is created here.")]
	public static ShellIdentityProvider Start()
	{
		RSA signingKey = RSA.Create(2048);
		LocalTestIdentityProvider provider = new()
		{
			Subject = ShellAppHost.USER_SUBJECT,
			DisplayName = ShellAppHost.USER_NAME,
			Roles = [ShellAppHost.USER_ROLE],
		};
		Uri authority = provider.StartOnRealKestrelServer(new RsaSecurityKey(signingKey) { KeyId = "test-key" }, "https://local-test-idp", AUDIENCE);

		return new ShellIdentityProvider(signingKey, provider, authority);
	}

	/// <summary>
	/// Obtains an access token for a service, with the authorization code flow: this provider has no other grant, and
	/// approves every request at once. Call it only while no user is signing in.
	/// </summary>
	/// <param name="subject">Who the token is for.</param>
	/// <param name="scope">The scopes of the token, separated by spaces.</param>
	/// <param name="cancellationToken">A token to stop waiting.</param>
	/// <returns>The access token.</returns>
	/// <exception cref="InvalidOperationException">The provider answered the authorization request with something other than a redirect.</exception>
	public async Task<string> RequestServiceTokenAsync(string subject, string scope, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(subject);
		ArgumentException.ThrowIfNullOrWhiteSpace(scope);

		using SocketsHttpHandler handler = new() { AllowAutoRedirect = false };
		using HttpClient client = new(handler, disposeHandler: false) { BaseAddress = Authority };

		string code;
		string user = Provider.Subject;
		Provider.Subject = subject;
		try
		{
			string query = $"response_type=code&client_id={SERVICE_CLIENT_ID}&redirect_uri={Uri.EscapeDataString(SERVICE_REDIRECT_URI)}&scope={Uri.EscapeDataString(scope)}&state=service";
			using HttpResponseMessage authorization = await client
				.GetAsync(new Uri($"connect/authorize?{query}", UriKind.Relative), cancellationToken)
				.ConfigureAwait(false);

			if (authorization.Headers.Location is not { } redirect)
			{
				string body = await authorization.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
				throw new InvalidOperationException(
					$"The identity provider answered the authorization request with {(int)authorization.StatusCode} {authorization.ReasonPhrase} instead of a redirect: {body}");
			}

			code = QueryHelpers.ParseQuery(redirect.Query)["code"].ToString();
		}
		finally
		{
			Provider.Subject = user;
		}

		using FormUrlEncodedContent form = new(new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["grant_type"] = "authorization_code",
			["client_id"] = SERVICE_CLIENT_ID,
			["redirect_uri"] = SERVICE_REDIRECT_URI,
			["code"] = code,
		});
		using HttpResponseMessage response = await client.PostAsync(new Uri("connect/token", UriKind.Relative), form, cancellationToken).ConfigureAwait(false);
		response.EnsureSuccessStatusCode();

		using JsonDocument tokens = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));

		return tokens.RootElement.GetProperty("access_token").GetString()!;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await Provider.DisposeAsync().ConfigureAwait(false);
		_signingKey.Dispose();
	}
}
