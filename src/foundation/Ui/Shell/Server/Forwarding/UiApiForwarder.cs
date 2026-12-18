// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.SignIn;
using GoldBull.Ui.Shell.Server.Tokens;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Yarp.ReverseProxy.Forwarder;

namespace GoldBull.Ui.Shell.Server.Forwarding;

/// <summary>
/// <c>/_api/{name}/{**rest}</c>: the browser's calls to the registered APIs, made with the signed-in user's token, which
/// never reaches the browser.
/// </summary>
/// <remarks>
/// A call needs a signed-in user and the anti-forgery header that a page of another site cannot add. Only registered APIs
/// are reached, and only below their base address. Of the browser's request headers only the listed ones go on. A call
/// that is still open when the sign-in ends, such as a stream of events, is cut off.
/// </remarks>
internal static partial class UiApiForwarder
{
	private const string EVENT_STREAM_MEDIA_TYPE = "text/event-stream";
	private const string NAME_PARAMETER = "name";

	private static readonly string[] _methods = ["GET", "HEAD", "POST", "PUT", "PATCH", "DELETE"];

	/// <summary>Maps the forwarder.</summary>
	/// <param name="endpoints">The endpoint builder of the host.</param>
	public static void Map(IEndpointRouteBuilder endpoints)
		=> endpoints
			.MapMethods($"/{UiHostEndpoints.FORWARDER_PATH}/{{{NAME_PARAMETER}}}/{{**rest}}", _methods, ForwardAsync)
			// Refused by the handler itself: an anonymous call gets 401, not a redirect to the identity provider.
			.AllowAnonymous();

	private static async Task ForwardAsync(HttpContext context)
	{
		UiHttpResponses.DisableStatusCodePages(context);

		if (context.User.Identity?.IsAuthenticated != true)
		{
			context.Response.StatusCode = StatusCodes.Status401Unauthorized;
			return;
		}

		if (!HasAntiForgeryHeader(context.Request))
		{
			context.Response.StatusCode = StatusCodes.Status403Forbidden;
			return;
		}

		string name = context.GetRouteValue(NAME_PARAMETER) as string ?? string.Empty;

		if (context.RequestServices.GetServices<UiDownstreamApi>().FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase)) is not { } api
			|| ResolveBaseAddress(context.RequestServices, api) is not { } baseAddress)
		{
			context.Response.StatusCode = StatusCodes.Status404NotFound;
			return;
		}

		if (!UiForwarderTarget.TryReadRemainder(context.Request, $"/{UiHostEndpoints.FORWARDER_PATH}/{name}", out string remainingPath)
			|| !UiForwarderTarget.TryBuild(baseAddress, remainingPath, context.Request.QueryString, out Uri? target))
		{
			context.Response.StatusCode = StatusCodes.Status400BadRequest;
			return;
		}

		CancellationToken signInEnded = CancellationToken.None;

		// Development has no sign-in that could end. Taken before the token is asked for, so that a sign-in that ends from
		// here on cancels the call.
		if (context.RequestServices.GetRequiredService<UiShellServerSettings>().AuthenticationMode == UiAuthenticationMode.Oidc)
		{
			if (await context.RequestServices.GetRequiredService<UiUserSessionStore>().TryGetAsync(context.User, context.RequestAborted).ConfigureAwait(false) is not { } session)
			{
				context.Response.StatusCode = StatusCodes.Status401Unauthorized;
				return;
			}

			signInEnded = session.Ended;
		}

		// The credential provider reads the user from the authentication state, as it does in a circuit.
		if (context.RequestServices.GetService<AuthenticationStateProvider>() is IHostEnvironmentAuthenticationStateProvider hostState)
		{
			hostState.SetAuthenticationState(Task.FromResult(new AuthenticationState(context.User)));
		}

		ApiCredentialResult credential;

		try
		{
			credential = await context.RequestServices
				.GetRequiredService<IApiCredentialProvider>()
				.GetCredentialAsync(api, context.RequestAborted)
				.ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			// The identity provider did not answer in time: the API is not at fault and nothing was sent to it.
			context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
			return;
		}

		if (credential.SignInRequired)
		{
			context.Response.StatusCode = StatusCodes.Status401Unauthorized;
			return;
		}

		UiShellServerOptions options = context.RequestServices.GetRequiredService<IOptions<UiShellServerOptions>>().Value;

		ForwarderRequestConfig configuration = new()
		{
			// A stream of events may stay silent for a long time; it ends when one side closes it.
			ActivityTimeout = AcceptsEventStream(context.Request) ? Timeout.InfiniteTimeSpan : options.ForwarderActivityTimeout,
			AllowResponseBuffering = false,
		};

		ForwarderError error = await context.RequestServices
			.GetRequiredService<IHttpForwarder>()
			.SendAsync(
				context,
				baseAddress.AbsoluteUri,
				context.RequestServices.GetRequiredService<UiForwarderInvoker>().Invoker,
				configuration,
				new UiForwarderTransformer(target, credential.Credential, options.ForwarderAdditionalRequestHeaders),
				signInEnded)
			.ConfigureAwait(false);

		if (error == ForwarderError.None)
		{
			return;
		}

		if (signInEnded.IsCancellationRequested)
		{
			// Not a failure of the API. A response that was already on its way is cut off; one that had not begun says why.
			if (!context.Response.HasStarted)
			{
				context.Response.StatusCode = StatusCodes.Status401Unauthorized;
			}

			return;
		}

		if (WasLeftByTheBrowser(error, configuration))
		{
			return;
		}

		LogForwardingFailed(context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(UiApiForwarder)), api.Name, error);
	}

	// A page that is left closes its stream of events and gives up its reads, which is no failure of the API. A response
	// body is also cancelled by the activity timeout, so there only a call that has none was ended by the browser.
	private static bool WasLeftByTheBrowser(ForwarderError error, ForwarderRequestConfig configuration)
		=> error is ForwarderError.RequestCanceled or ForwarderError.RequestBodyCanceled or ForwarderError.ResponseBodyClient
			|| (error == ForwarderError.ResponseBodyCanceled && configuration.ActivityTimeout == Timeout.InfiniteTimeSpan);

	private static bool HasAntiForgeryHeader(HttpRequest request)
	{
		if (!string.Equals(request.Headers[UiHostEndpoints.ANTI_FORGERY_HEADER_NAME].ToString(), UiHostEndpoints.ANTI_FORGERY_HEADER_VALUE, StringComparison.Ordinal))
		{
			return false;
		}

		// Where the browser says where the request comes from, it has to come from this origin, whatever CORS allows.
		string site = request.Headers["Sec-Fetch-Site"].ToString();

		return site.Length == 0 || site is "same-origin" or "none";
	}

	// The same address a client of the API in this process uses: what the host configured for the named client, or else
	// the registered one.
	private static Uri? ResolveBaseAddress(IServiceProvider services, UiDownstreamApi api)
	{
		using HttpClient client = services.GetRequiredService<IHttpClientFactory>().CreateClient(api.Name);
		Uri? address = client.BaseAddress ?? api.ServerBaseAddress;

		if (address is not { IsAbsoluteUri: true } || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
		{
			return null;
		}

		return address.AbsolutePath.EndsWith('/') ? address : new Uri(address.GetLeftPart(UriPartial.Path) + "/");
	}

	private static bool AcceptsEventStream(HttpRequest request)
		=> request.Headers.Accept.Any(static value => value?.Contains(EVENT_STREAM_MEDIA_TYPE, StringComparison.OrdinalIgnoreCase) == true);

	[LoggerMessage(LogLevel.Warning, "Forwarding a call to the API '{api}' failed: {error}.")]
	private static partial void LogForwardingFailed(ILogger logger, string api, ForwarderError error);
}
