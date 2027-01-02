// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Diagnostics;

namespace GoldBull.Apps.OpsRotaPlus.Server.Internal;

// The requests that programs make: the API, the health check and the webhooks. Everything else is a screen.
internal sealed class ServicePaths(PathString webhookRoutePrefix)
{
	private static readonly PathString _api = new("/opsrotaplus/v1");

	private static readonly PathString _health = new("/health");

	public bool Contain(PathString path) =>
		path.StartsWithSegments(_api, StringComparison.OrdinalIgnoreCase)
		|| path.StartsWithSegments(_health, StringComparison.OrdinalIgnoreCase)
		|| (path.StartsWithSegments(webhookRoutePrefix, StringComparison.OrdinalIgnoreCase)
			&& path.Value?.Contains("/webhooks/", StringComparison.OrdinalIgnoreCase) == true);

	// Turns off the status page of the shell, which is the inner one. The one of the host still writes problem details.
	public static void KeepOwnAnswer(HttpContext context)
	{
		if (context.Features.Get<IStatusCodePagesFeature>() is { } pages)
		{
			pages.Enabled = false;
		}
	}
}

// A refused request never reaches the middleware behind authorization, so the status page is turned off here.
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class ServiceAuthorizationResultHandler(ServicePaths paths) : IAuthorizationMiddlewareResultHandler
{
	private readonly AuthorizationMiddlewareResultHandler _default = new();

	public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
	{
		if (!authorizeResult.Succeeded && paths.Contain(context.Request.Path))
		{
			ServicePaths.KeepOwnAnswer(context);
		}

		return _default.HandleAsync(next, context, policy, authorizeResult);
	}
}

// Without it the shell would answer a failed API request with its error page.
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed partial class ServiceExceptionHandler(ServicePaths paths, IProblemDetailsService problems, ILogger<ServiceExceptionHandler> logger) : IExceptionHandler
{
	public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
	{
		// The handler of the screens has already replaced the path, and keeps the one that was asked for.
		string original = httpContext.Features.Get<IExceptionHandlerPathFeature>()?.Path ?? httpContext.Request.Path.Value ?? string.Empty;

		if (!paths.Contain(new PathString(original)))
		{
			return false;
		}

		// An exception that is handled is no longer logged by the framework.
		LogFailure(exception);
		httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

		return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext }).ConfigureAwait(false);
	}

	[LoggerMessage(Level = LogLevel.Error, Message = "A request of the API failed.")]
	private partial void LogFailure(Exception exception);
}
