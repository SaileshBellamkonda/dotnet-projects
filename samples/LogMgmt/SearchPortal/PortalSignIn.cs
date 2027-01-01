// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text.Encodings.Web;

using GoldBull.Ui;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.LogMgmt.SearchPortal;

/// <summary>
/// A sign-in without a password for the two users: a cookie for the pages and, for the screens' calls to the API, a token
/// that only this process knows. A real host signs in with OpenID Connect, and the shell forwards the user's token.
/// </summary>
internal static class PortalSignIn
{
	private const string SCHEME = "Portal";
	private const string COOKIE_SCHEME = "PortalCookie";
	private const string TOKEN_SCHEME = "PortalToken";
	private const string BEARER = "Bearer ";

	public static void Add(IServiceCollection services)
	{
		services.AddSingleton<Tokens>();
		services
			.AddAuthentication(static options =>
			{
				options.DefaultScheme = SCHEME;
				options.DefaultAuthenticateScheme = SCHEME;
				options.DefaultChallengeScheme = SCHEME;
				options.DefaultForbidScheme = SCHEME;
			})
			.AddPolicyScheme(SCHEME, null, static options => options.ForwardDefaultSelector = static context
				=> context.Request.Headers.Authorization.ToString().StartsWith(BEARER, StringComparison.Ordinal) ? TOKEN_SCHEME : COOKIE_SCHEME)
			.AddCookie(COOKIE_SCHEME, static options =>
			{
				options.LoginPath = "/sample/sign-in";
				// A refusal answers 403 instead of leading to a page that the sample does not have.
				options.Events.OnRedirectToAccessDenied = static context =>
				{
					context.Response.StatusCode = StatusCodes.Status403Forbidden;
					return Task.CompletedTask;
				};
			})
			.AddScheme<AuthenticationSchemeOptions, TokenHandler>(TOKEN_SCHEME, static _ => { });
		// In place of the shell's development provider, which sends nothing.
		services.Replace(ServiceDescriptor.Scoped<IApiCredentialProvider, Credential>());
	}

	public static void Map(IEndpointRouteBuilder endpoints)
	{
		endpoints.MapGet("/sample/sign-in", static () => Results.Content(
			"<!DOCTYPE html><title>Sign in</title><h1>Sign in to the sample</h1>"
			+ $"<form method=\"post\" action=\"/sample/sign-in?user={PortalUsers.ALICE}\"><button>Alice: everything</button></form>"
			+ $"<form method=\"post\" action=\"/sample/sign-in?user={PortalUsers.BOB}\"><button>Bob: the shop application only</button></form>",
			"text/html"));
		endpoints.MapPost("/sample/sign-in", static async (string user, HttpContext context) =>
		{
			if (!PortalUsers.Exists(user))
			{
				return Results.BadRequest();
			}

			await context.SignInAsync(COOKIE_SCHEME, PortalUsers.Principal(user, COOKIE_SCHEME)).ConfigureAwait(false);

			return Results.LocalRedirect("/logs");
		});
	}

	private sealed class Tokens
	{
		private readonly Dictionary<string, string> _byUser = new(StringComparer.Ordinal)
		{
			[PortalUsers.ALICE] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
			[PortalUsers.BOB] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
		};

		public string? Of(string? user) => user is not null && _byUser.TryGetValue(user, out string? token) ? token : null;

		public string? UserOf(string token) => _byUser.FirstOrDefault(entry => entry.Value == token).Key;
	}

	private sealed class TokenHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, Tokens tokens)
		: AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
	{
		protected override Task<AuthenticateResult> HandleAuthenticateAsync()
			=> Task.FromResult(tokens.UserOf(Request.Headers.Authorization.ToString()[BEARER.Length..]) is { } user
				? AuthenticateResult.Success(new AuthenticationTicket(PortalUsers.Principal(user, Scheme.Name), Scheme.Name))
				: AuthenticateResult.Fail("The token is not known."));
	}

	// What the screens send: the token of the user whose page it is.
	private sealed class Credential(AuthenticationStateProvider authentication, Tokens tokens) : IApiCredentialProvider
	{
		public async ValueTask<ApiCredentialResult> GetCredentialAsync(UiDownstreamApi api, CancellationToken cancellationToken = default)
		{
			AuthenticationState state = await authentication.GetAuthenticationStateAsync().ConfigureAwait(false);

			return tokens.Of(state.User.FindFirst("sub")?.Value) is { } token
				? ApiCredentialResult.FromCredential(new ApiCredential("Authorization", BEARER + token))
				: ApiCredentialResult.RequiresSignIn;
		}
	}
}
