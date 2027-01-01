// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;

namespace GoldBull.Apps.OpsRotaPlus.Server.Internal;

// The screens beside the API: the UI shell signs users in with a cookie, and the API stays on bearer tokens.
internal static class HostScreens
{
	private const string AUTHENTICATION = "Authentication";

	private const string CLIENT_SECRET = $"{AUTHENTICATION}:Oidc:ClientSecret";

	private const string RENDER_MODE = "Ui:RenderMode";

	private const string SCOPE_CLAIM = "scope";

	// The shell reads the client secret as it is written, while every secret of this host is a reference.
	public static async Task ResolveClientSecretAsync(IConfiguration configuration, SecretSettings secrets, CancellationToken cancellationToken = default)
	{
		if (await secrets.ReadAsync(configuration.GetSection(CLIENT_SECRET), cancellationToken).ConfigureAwait(false) is { } secret)
		{
			configuration[CLIENT_SECRET] = secret;
		}
	}

	// Call it after the API is registered: the default scheme that is set last wins, and the screens need the cookie.
	public static void AddHostScreens(this WebApplicationBuilder builder, string webhookRoutePrefix)
	{
		// There is no browser half to run the screens in.
		if (builder.Configuration[RENDER_MODE] is { Length: > 0 } mode && !string.Equals(mode, "Server", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"{RENDER_MODE} must be Server.");
		}

		IServiceCollection services = builder.Services;
		services.AddUiShell(static options =>
		{
			options.ProductName = "OpsRotaPlus";
			options.StartPage = "/opsrotaplus";
		});
		builder.AddUiShellServer(AUTHENTICATION);
		services.AddOpsRotaPlusUi(builder.Configuration);
		services.PostConfigure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, static oidc => KeepGrantedScopes(oidc));

		ServicePaths paths = new(new PathString(webhookRoutePrefix.TrimEnd('/')));
		services.AddSingleton(paths);
		services.AddSingleton<IAuthorizationMiddlewareResultHandler, ServiceAuthorizationResultHandler>();
		services.AddExceptionHandler<ServiceExceptionHandler>();
	}

	public static void MapHostScreens(this WebApplication app)
	{
		app.Services.VerifyUiHost();
		app.MapUiShellServer<ShellDocument>();

		// The shell shows a page for a failed request. A request for the API keeps the answer of the API.
		ServicePaths paths = app.Services.GetRequiredService<ServicePaths>();
		app.Use((context, next) =>
		{
			if (paths.Contain(context.Request.Path))
			{
				ServicePaths.KeepOwnAnswer(context);
			}

			return next(context);
		});
	}

	// The screens offer what the user's scopes allow. A sign-in's identity token names none, so they come from the token
	// response, or from the request where the provider leaves them out because it granted what was asked (RFC 6749, 5.1).
	private static void KeepGrantedScopes(OpenIdConnectOptions oidc)
	{
		Func<TokenValidatedContext, Task> validated = oidc.Events.OnTokenValidated;
		oidc.Events.OnTokenValidated = async context =>
		{
			await validated(context).ConfigureAwait(false);

			if (context.Principal?.Identity is not ClaimsIdentity identity)
			{
				return;
			}

			string granted = context.TokenEndpointResponse?.Scope is { Length: > 0 } answered ? answered : string.Join(' ', context.Options.Scope);

			// Some providers name a scope after its API, such as api://rota/opsrotaplus.read.
			IEnumerable<string> names = granted.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static scope => scope[(scope.LastIndexOf('/') + 1)..]);
			identity.AddClaim(new Claim(SCOPE_CLAIM, string.Join(' ', names)));
		};
	}
}
