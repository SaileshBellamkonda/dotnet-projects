// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;

using GoldBull.OpsRotaPlus.Api.Client;
using GoldBull.Ui;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.ConsoleHost;

/// <summary>
/// What replaces an identity provider in this sample. The shell's development sign-in gives the screens no token, so the
/// screens send the API a key that this process made up, and the signed-in developer is given every scope. A real host
/// signs people in with OpenID Connect, and the API checks their tokens.
/// </summary>
internal static class DevelopmentAccess
{
	/// <summary>The external id of the user that the development sign-in of the shell is.</summary>
	public const string USER_ID = "development";

	/// <summary>The authentication scheme of the API.</summary>
	public const string SCHEME = "SampleDevelopment";

	/// <summary>The header that carries the key.</summary>
	public const string HEADER = "X-Sample-Key";

	private const string SCOPE_CLAIM = "scope";

	/// <summary>Registers the key, the scheme of the API, the credential of the screens and their scopes.</summary>
	/// <param name="services">The services, after the shell is registered.</param>
	public static void AddDevelopmentAccess(this IServiceCollection services)
	{
		SampleApiKey key = new(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
		services.AddSingleton(key);
		services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, KeyHandler>(SCHEME, static _ => { });
		services.Replace(ServiceDescriptor.Singleton<IApiCredentialProvider>(new KeyCredentialProvider(key)));
		services.AddSingleton<IClaimsTransformation, AllScopes>();
	}

	private static ClaimsPrincipal Developer() => new(new ClaimsIdentity(
		[new Claim("sub", USER_ID), new Claim("name", "Developer"), new Claim(SCOPE_CLAIM, string.Join(' ', OpsRotaPlusApiPolicyNames.All))],
		SCHEME, "name", "role"));

	private sealed class KeyCredentialProvider(SampleApiKey key) : IApiCredentialProvider
	{
		public ValueTask<ApiCredentialResult> GetCredentialAsync(UiDownstreamApi api, CancellationToken cancellationToken = default)
			=> ValueTask.FromResult(ApiCredentialResult.FromCredential(new ApiCredential(HEADER, key.Value)));
	}

	// The screens offer what the scope claim allows.
	private sealed class AllScopes : IClaimsTransformation
	{
		public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal) => Task.FromResult(
			principal.HasClaim("sub", USER_ID) && !principal.HasClaim(static claim => claim.Type == SCOPE_CLAIM) ? Developer() : principal);
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the authentication handler provider.")]
	private sealed class KeyHandler(
		IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, SampleApiKey key)
		: AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
	{
		protected override Task<AuthenticateResult> HandleAuthenticateAsync()
		{
			byte[] given = Encoding.UTF8.GetBytes(Request.Headers[HEADER].ToString());

			return Task.FromResult(CryptographicOperations.FixedTimeEquals(given, Encoding.UTF8.GetBytes(key.Value))
				? AuthenticateResult.Success(new AuthenticationTicket(Developer(), Scheme.Name))
				: AuthenticateResult.NoResult());
		}
	}
}

/// <summary>The key that the API of this process accepts, made up at each start and never written anywhere.</summary>
/// <param name="Value">The key.</param>
internal sealed record SampleApiKey(string Value)
{
	/// <inheritdoc/>
	public override string ToString() => nameof(SampleApiKey);
}
