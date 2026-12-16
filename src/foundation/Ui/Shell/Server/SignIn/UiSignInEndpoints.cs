// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.Tokens;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Shell.Server.SignIn;

/// <summary>
/// The endpoints that start a sign-in and sign out.
/// </summary>
/// <remarks>
/// They are allowed anonymously and decide themselves, and their refusals are not turned into error pages.
/// </remarks>
internal static class UiSignInEndpoints
{
	private const int MAXIMUM_DECODING_PASSES = 4;

	/// <summary>Maps the endpoints.</summary>
	/// <param name="endpoints">The endpoint builder of the host.</param>
	public static void Map(IEndpointRouteBuilder endpoints)
	{
		endpoints.MapGet("/" + UiHostEndpoints.SIGN_IN_PATH, SignInAsync).AllowAnonymous();
		endpoints.MapGet("/" + UiHostEndpoints.SIGN_OUT_PATH, ConfirmSignOutAsync).AllowAnonymous();
		endpoints.MapPost("/" + UiHostEndpoints.SIGN_OUT_PATH, SignOutAsync).AllowAnonymous();
	}

	/// <summary>
	/// Gets the address of the start page: the path base of the request, or <c>/</c> when a redirect to it would leave the
	/// origin of the application.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>A path of this application, percent-encoded.</returns>
	/// <remarks>
	/// The shell checks the path base it takes from the configuration and from a forwarded header; one that the host's own
	/// pipeline or its server set is checked here, where the redirect is built on it.
	/// </remarks>
	internal static string StartPage(HttpRequest request)
	{
		string start = $"{request.PathBase}/";

		if (IsLocalUrl(start))
		{
			return start;
		}

		return "/";
	}

	/// <summary>
	/// Gets where to send the user after signing in: the requested path when it stays inside the application, otherwise
	/// the start page.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="requested">The requested address, as received.</param>
	/// <returns>A path of this application.</returns>
	/// <remarks>
	/// Under a path base the address has to be the path base itself or lie below it, which is judged at a path segment, so
	/// <c>/app0010</c> is not below <c>/app001</c>, and without a dot segment, which a browser resolves before it follows the
	/// redirect. The path base is compared as an address holds it, percent-encoded. Without a path base only what
	/// <see cref="LocalReturnUrl"/> checks applies.
	/// </remarks>
	private static string ReturnAddress(HttpRequest request, string requested)
	{
		string start = StartPage(request);
		string address = LocalReturnUrl.Normalize(requested, start);

		// A Location header holds visible ASCII only; a browser sends the address percent-encoded.
		if (!address.All(static character => character is > ' ' and <= '~'))
		{
			return start;
		}

		if (IsLocalUrl(address) && StaysBelow(address, request.PathBase))
		{
			return address;
		}

		return start;
	}

	private static bool StaysBelow(string address, PathString pathBase)
	{
		// Encoded, as the requested address and the start page are.
		string prefix = pathBase.ToUriComponent().TrimEnd('/');

		if (prefix.Length == 0)
		{
			return true;
		}

		int end = address.AsSpan().IndexOfAny('?', '#');
		string path = end < 0 ? address : address[..end];

		// The path base itself, or something below it: the character after the prefix has to end the path or start a segment.
		return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
			&& (path.Length == prefix.Length || path[prefix.Length] == '/')
			&& !HasDotSegment(path);
	}

	/// <summary>Gets whether a path holds a dot segment, in any way a browser or a server may read one.</summary>
	/// <param name="path">The path.</param>
	/// <returns><see langword="true"/> for a <c>.</c> or <c>..</c> segment, or a path that is still encoded after every pass.</returns>
	/// <remarks>
	/// A browser reads <c>.</c> and <c>..</c> (also written <c>%2E</c>) as dot segments, and a backslash as a slash, before
	/// it asks the server; a server may decode a segment again and drop what follows a semicolon. Every such reading counts.
	/// </remarks>
	internal static bool HasDotSegment(string path)
	{
		string current = path;

		for (int pass = 0; pass < MAXIMUM_DECODING_PASSES; pass++)
		{
			if (current.Split('/', '\\').Any(static segment => segment.Split(';')[0].Trim() is "." or ".."))
			{
				return true;
			}

			string decoded = Uri.UnescapeDataString(current);

			if (string.Equals(decoded, current, StringComparison.Ordinal))
			{
				return false;
			}

			current = decoded;
		}

		// Still changing after every pass: obscured on purpose.
		return true;
	}

	private static async Task SignInAsync(HttpContext context)
	{
		UiHttpResponses.PrepareForOwnResponse(context);
		string address = ReturnAddress(context.Request, context.Request.Query[UiHostEndpoints.RETURN_URL_PARAMETER].ToString());

		if (IsDevelopmentMode(context))
		{
			context.Response.Redirect(address);
			return;
		}

		await context.ChallengeAsync(OpenIdConnectDefaults.AuthenticationScheme, new AuthenticationProperties { RedirectUri = address }).ConfigureAwait(false);
	}

	private static async Task ConfirmSignOutAsync(HttpContext context)
	{
		UiHttpResponses.DisableStatusCodePages(context);

		if (IsDevelopmentMode(context) || context.User.Identity?.IsAuthenticated != true)
		{
			context.Response.Headers.CacheControl = "no-store";
			context.Response.Redirect(StartPage(context.Request));
			return;
		}

		// The anti-forgery service marks a response that carries its token as not to be stored, and warns when it finds
		// caching headers of someone else, so none is written here.
		AntiforgeryTokenSet tokens = context.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context);

		await UiSignInPages.WriteSignOutConfirmationAsync(context, tokens).ConfigureAwait(false);
	}

	private static async Task SignOutAsync(HttpContext context)
	{
		UiHttpResponses.PrepareForOwnResponse(context);

		if (!await context.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(context).ConfigureAwait(false))
		{
			context.Response.StatusCode = StatusCodes.Status400BadRequest;
			return;
		}

		string start = StartPage(context.Request);

		if (IsDevelopmentMode(context))
		{
			context.Response.Redirect(start);
			return;
		}

		AuthenticateResult signedIn = await context.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);
		string? identityToken = signedIn.Principal is { } user
			? await context.RequestServices.GetRequiredService<UiUserTokens>().EndSessionAsync(user, context.RequestAborted).ConfigureAwait(false)
			: null;

		await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);

		AuthenticationProperties properties = new() { RedirectUri = start };

		if (identityToken is not null)
		{
			properties.SetParameter(UiOidcSignIn.ID_TOKEN_HINT_PARAMETER, identityToken);
		}

		// Ends the session at the identity provider too, which sends the browser back to the start page.
		await context.SignOutAsync(OpenIdConnectDefaults.AuthenticationScheme, properties).ConfigureAwait(false);
	}

	// The name is the one of ASP.NET Core's check: the code scan takes a method of this name as the guard of a redirect.
	private static bool IsLocalUrl(string url) => LocalReturnUrl.IsLocal(url);

	private static bool IsDevelopmentMode(HttpContext context)
		=> context.RequestServices.GetRequiredService<UiShellServerSettings>().AuthenticationMode == UiAuthenticationMode.Development;
}
