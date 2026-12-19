// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;
using Duende.IdentityModel.Client;

using GoldBull.Ui.Shell.Server.Tokens;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace GoldBull.Ui.Shell.Server.SignIn;

/// <summary>
/// Signs users in with a cookie and OpenID Connect, and keeps their tokens on the server.
/// </summary>
internal static class UiOidcSignIn
{
	/// <summary>The name under which a sign-out hands the identity token to the OpenID Connect handler.</summary>
	public const string ID_TOKEN_HINT_PARAMETER = "ui.id_token_hint";

	// Names, in the state of a sign-in, the sign-in the browser already had when it started the new one.
	private const string PREVIOUS_SIGN_IN_ITEM = "ui.previous_session";

	/// <summary>Checks that no API would get a token meant for another one as well.</summary>
	/// <param name="apis">The registered APIs.</param>
	/// <exception cref="InvalidOperationException">More than one API is registered and one has neither scopes nor a resource.</exception>
	public static void VerifyApis(IEnumerable<UiDownstreamApi> apis)
	{
		UiDownstreamApi[] registered = [.. apis];

		if (registered.Select(static api => api.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() < 2)
		{
			return;
		}

		// Such an API would get the access token of the sign-in, which carries the scopes of all of them.
		string[] unrestricted = [.. registered
			.Where(static api => string.IsNullOrWhiteSpace(api.Resource) && api.Scopes.All(string.IsNullOrWhiteSpace))
			.Select(static api => $"'{api.Name}'")];

		if (unrestricted.Length > 0)
		{
			throw new InvalidOperationException(
				$"With more than one API behind sign-in each needs scopes or a resource of its own. These have neither: {string.Join(", ", unrestricted)}. Set {nameof(UiDownstreamApi.Scopes)} or {nameof(UiDownstreamApi.Resource)} of the {nameof(UiDownstreamApi)}.");
		}
	}

	/// <summary>Adds cookie and OpenID Connect authentication with refresh on the server.</summary>
	/// <param name="services">The services of the host.</param>
	/// <param name="oidc">The configured identity provider.</param>
	public static void Add(IServiceCollection services, UiOidcSettings oidc)
	{
		// Before Duende's registration, whose own store would keep the tokens in the cookie.
		services.AddSingleton<IUserTokenStore>(static provider => provider.GetRequiredService<UiUserSessionStore>());
		services.AddScoped<UiUserTokens>();
		services.TryAddScoped<IApiCredentialProvider, UiServerApiCredentialProvider>();

		services
			.AddAuthentication(static authentication =>
			{
				authentication.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
				authentication.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
				// Without this, refusing a signed-in user would be handed to the identity provider as well.
				authentication.DefaultForbidScheme = CookieAuthenticationDefaults.AuthenticationScheme;
			})
			.AddCookie(CookieAuthenticationDefaults.AuthenticationScheme)
			.AddOpenIdConnect(OpenIdConnectDefaults.AuthenticationScheme, static _ => { });

		services
			.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
			.Configure<IOptions<UiShellServerOptions>>(static (cookie, server) => ConfigureCookie(cookie, server.Value))
			// After the host's own configuration, so that a handler it sets is kept as well.
			.PostConfigure(FollowCookie);

		services
			.AddOptions<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme)
			.Configure<IEnumerable<UiDownstreamApi>>((options, apis) => ConfigureOpenIdConnect(options, oidc, apis));

		services.AddOpenIdConnectAccessTokenManagement(static management =>
		{
			management.ChallengeScheme = Scheme.Parse(OpenIdConnectDefaults.AuthenticationScheme);
			// As the OpenID Connect handler redeems the code: the secret goes into the form, which also suits a public client.
			management.ClientCredentialStyle = ClientCredentialStyle.PostBody;
		});
	}

	private static void ConfigureCookie(CookieAuthenticationOptions cookie, UiShellServerOptions server)
	{
		cookie.Cookie.HttpOnly = true;
		cookie.Cookie.IsEssential = true;
		cookie.Cookie.SameSite = SameSiteMode.Lax;
		cookie.Cookie.SecurePolicy = CookieSecurePolicy.Always;
		cookie.ExpireTimeSpan = server.SessionIdleTimeout;
		cookie.SlidingExpiration = true;
		cookie.LoginPath = "/" + UiHostEndpoints.SIGN_IN_PATH;
		cookie.ReturnUrlParameter = UiHostEndpoints.RETURN_URL_PARAMETER;
		cookie.Events.OnValidatePrincipal = ValidateSessionAsync;
		cookie.Events.OnRedirectToAccessDenied = static context => UiSignInPages.WriteAccessDeniedAsync(context.HttpContext);
	}

	// What ends a sign-in beside the shell's own sign-out: a new one in the same browser, and anything that deletes the
	// cookie - a sign-out by the host's own code or the front-channel sign-out of the identity provider.
	private static void FollowCookie(CookieAuthenticationOptions cookie)
	{
		Func<CookieSigningInContext, Task> signingIn = cookie.Events.OnSigningIn;
		cookie.Events.OnSigningIn = async context =>
		{
			await signingIn(context).ConfigureAwait(false);
			await EndPreviousSignInAsync(context).ConfigureAwait(false);
		};

		Func<CookieSigningOutContext, Task> signingOut = cookie.Events.OnSigningOut;
		cookie.Events.OnSigningOut = async context =>
		{
			await signingOut(context).ConfigureAwait(false);
			await EndSignedOutSignInAsync(context).ConfigureAwait(false);
		};
	}

	private static async Task EndPreviousSignInAsync(CookieSigningInContext context)
	{
		if (!context.Properties.Items.TryGetValue(PREVIOUS_SIGN_IN_ITEM, out string? previous))
		{
			return;
		}

		context.Properties.Items.Remove(PREVIOUS_SIGN_IN_ITEM);

		if (!string.IsNullOrEmpty(previous))
		{
			await context.HttpContext.RequestServices.GetRequiredService<UiUserSessionStore>()
				.EndByIdAsync(previous)
				.WaitAsync(context.HttpContext.RequestAborted)
				.ConfigureAwait(false);
		}
	}

	private static async Task EndSignedOutSignInAsync(CookieSigningOutContext context)
	{
		UiUserSessionStore sessions = context.HttpContext.RequestServices.GetRequiredService<UiUserSessionStore>();
		// The cookie is read here: during the front-channel sign-out the request has no user yet, and asking the handler to
		// authenticate would come back to this method when it refuses the cookie.
		string? cookie = context.Options.CookieManager.GetRequestCookie(context.HttpContext, context.Options.Cookie.Name!);
		ClaimsPrincipal? fromCookie = string.IsNullOrEmpty(cookie) ? null : context.Options.TicketDataFormat.Unprotect(cookie)?.Principal;

		foreach (ClaimsPrincipal? user in new[] { context.HttpContext.User, fromCookie })
		{
			if (user is not null && await sessions.TryGetAsync(user, context.HttpContext.RequestAborted).ConfigureAwait(false) is { } session)
			{
				await sessions.EndAsync(session).WaitAsync(context.HttpContext.RequestAborted).ConfigureAwait(false);
			}
		}
	}

	private static void ConfigureOpenIdConnect(OpenIdConnectOptions options, UiOidcSettings oidc, IEnumerable<UiDownstreamApi> apis)
	{
		options.Authority = oidc.Authority;
		options.ClientId = oidc.ClientId;
		options.ClientSecret = oidc.ClientSecret;
		options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
		options.ResponseType = OpenIdConnectResponseType.Code;
		options.UsePkce = true;
		// The tokens stay on the server, never in the cookie.
		options.SaveTokens = false;
		options.MapInboundClaims = false;
		options.GetClaimsFromUserInfoEndpoint = true;
		options.TokenValidationParameters.NameClaimType = oidc.NameClaimType;
		options.TokenValidationParameters.RoleClaimType = oidc.RoleClaimType;
		options.ClaimActions.MapUniqueJsonKey(oidc.NameClaimType, oidc.NameClaimType);
		options.ClaimActions.MapJsonKey(oidc.RoleClaimType, oidc.RoleClaimType);

		// A token can only be narrowed to what the user consented to at sign-in, so ask for every API's scopes.
		options.Scope.Clear();

		foreach (string scope in oidc.Scopes.Concat(apis.SelectMany(static api => api.Scopes)).Distinct(StringComparer.Ordinal))
		{
			options.Scope.Add(scope);
		}

		Func<TokenValidatedContext, Task> tokenValidated = options.Events.OnTokenValidated;
		options.Events.OnTokenValidated = async context =>
		{
			await tokenValidated(context).ConfigureAwait(false);
			await StartSessionAsync(context).ConfigureAwait(false);
		};

		Func<RedirectContext, Task> redirectForSignOut = options.Events.OnRedirectToIdentityProviderForSignOut;
		options.Events.OnRedirectToIdentityProviderForSignOut = async context =>
		{
			await redirectForSignOut(context).ConfigureAwait(false);
			CompleteSignOut(context);
		};

		Func<RedirectContext, Task> redirect = options.Events.OnRedirectToIdentityProvider;
		options.Events.OnRedirectToIdentityProvider = async context =>
		{
			await redirect(context).ConfigureAwait(false);
			RememberPreviousSignIn(context);
		};

		Func<RemoteSignOutContext, Task> remoteSignOut = options.Events.OnRemoteSignOut;
		options.Events.OnRemoteSignOut = async context =>
		{
			await remoteSignOut(context).ConfigureAwait(false);
			await EndProviderSessionAsync(context).ConfigureAwait(false);
		};
	}

	// It travels in the protected state to the callback, which cannot count on the sign-in cookie: a callback that is
	// posted from another site does not carry it.
	private static void RememberPreviousSignIn(RedirectContext context)
	{
		if (context.HttpContext.User.FindFirst(UiUserSessionStore.SESSION_CLAIM)?.Value is { Length: > 0 } previous)
		{
			context.Properties.Items[PREVIOUS_SIGN_IN_ITEM] = previous;
		}
	}

	// The front channel of an identity provider on another site arrives without the cookie, so the sign-ins are found by
	// what the identity provider calls its session. A sign-out that may have left one alive is not answered with success.
	private static async Task EndProviderSessionAsync(RemoteSignOutContext context)
	{
		if (context.Result is not null || context.ProtocolMessage is not { Iss.Length: > 0, Sid.Length: > 0 } message)
		{
			return;
		}

		bool complete = await context.HttpContext.RequestServices.GetRequiredService<UiUserSessionStore>()
			.EndByProviderSessionAsync(message.Iss, message.Sid)
			.WaitAsync(context.HttpContext.RequestAborted)
			.ConfigureAwait(false);

		if (!complete)
		{
			// The handler goes on and clears the cookie, keeping the status.
			context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
		}
	}

	private static async Task StartSessionAsync(TokenValidatedContext context)
	{
		if (context.Result is not null)
		{
			return;
		}

		OpenIdConnectMessage? response = context.TokenEndpointResponse;

		if (context.Principal?.Identity is not ClaimsIdentity identity
			|| context.Principal.FindFirst("sub")?.Value is not { Length: > 0 } subject
			|| response is null
			|| string.IsNullOrEmpty(response.AccessToken))
		{
			context.Fail("The identity provider answered without a subject or an access token.");
			return;
		}

		TimeProvider timeProvider = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
		UserToken token = new()
		{
			AccessToken = AccessToken.Parse(response.AccessToken),
			AccessTokenType = AccessTokenType.ParseOrDefault(response.TokenType),
			ClientId = ClientId.Parse(context.Options.ClientId!),
			Expiration = long.TryParse(response.ExpiresIn, NumberStyles.None, CultureInfo.InvariantCulture, out long seconds) && seconds > 0
				? timeProvider.GetUtcNow().AddSeconds(seconds)
				: DateTimeOffset.MaxValue,
			RefreshToken = string.IsNullOrEmpty(response.RefreshToken) ? null : RefreshToken.Parse(response.RefreshToken),
			Scope = Scope.ParseOrDefault(response.Scope),
		};

		(string, string)? providerSession =
			context.Principal.FindFirst("iss")?.Value is { Length: > 0 } issuer && context.Principal.FindFirst("sid")?.Value is { Length: > 0 } providerSessionId
				? (issuer, providerSessionId)
				: null;
		string session = await context.HttpContext.RequestServices.GetRequiredService<UiUserSessionStore>()
			.CreateAsync(subject, token, string.IsNullOrEmpty(response.IdToken) ? null : response.IdToken, providerSession, context.HttpContext.RequestAborted)
			.ConfigureAwait(false);

		identity.AddClaim(new Claim(UiUserSessionStore.SESSION_CLAIM, session));
	}

	private static void CompleteSignOut(RedirectContext context)
	{
		if (context.Properties.GetParameter<string>(ID_TOKEN_HINT_PARAMETER) is { } identityToken)
		{
			context.ProtocolMessage.IdTokenHint = identityToken;
		}

		// An identity provider without an end-session endpoint: the user is only signed out here.
		if (string.IsNullOrEmpty(context.ProtocolMessage.IssuerAddress))
		{
			context.Response.Redirect(context.Properties.RedirectUri ?? UiSignInEndpoints.StartPage(context.Request));
			context.HandleResponse();
		}
	}

	private static async Task ValidateSessionAsync(CookieValidatePrincipalContext context)
	{
		UiUserSessionStore sessions = context.HttpContext.RequestServices.GetRequiredService<UiUserSessionStore>();

		// A cookie whose tokens are gone - after a restart, a sign-out elsewhere or a long pause - signs nobody in.
		if (context.Principal is null || await sessions.TryTouchAsync(context.Principal, context.HttpContext.RequestAborted).ConfigureAwait(false) is null)
		{
			context.RejectPrincipal();
			await context.HttpContext.SignOutAsync(context.Scheme.Name).ConfigureAwait(false);
		}
	}
}
