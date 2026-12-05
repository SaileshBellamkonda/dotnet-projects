// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Primitives;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// Answers 403 to a request that carries the <c>Origin</c> of another site: nobody signs in to the demo, and its control
/// routes take an optional body, so a page of another site could otherwise start or stop instances with a plain form post.
/// </summary>
/// <remarks>
/// A request without an <c>Origin</c> header passes, as a client that is not a browser sends none. A request whose
/// <c>Origin</c> is the scheme and host it was sent to passes, which covers the screens' own pages and their circuit
/// socket at either loopback spelling. Everything else is refused, the literal <c>null</c> included.
/// </remarks>
internal static class DemoOriginCheck
{
	private const string ORIGIN_HEADER = "Origin";

	/// <summary>Adds the check to the pipeline of an app; call it before the endpoints are mapped.</summary>
	/// <param name="app">The app to add it to.</param>
	/// <returns>The same app, for chaining.</returns>
	public static IApplicationBuilder UseDemoOriginCheck(this IApplicationBuilder app)
	{
		ArgumentNullException.ThrowIfNull(app);

		return app.Use(InvokeAsync);
	}

	/// <summary>Lets the request through, or answers it with 403.</summary>
	/// <param name="context">The request.</param>
	/// <param name="next">What runs when the request passes.</param>
	/// <returns>A task that completes when the request has been handled.</returns>
	public static Task InvokeAsync(HttpContext context, RequestDelegate next)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(next);

		if (!context.Request.Headers.TryGetValue(ORIGIN_HEADER, out StringValues origins) || IsOwnOrigin(context.Request, origins))
		{
			return next(context);
		}

		context.Response.StatusCode = StatusCodes.Status403Forbidden;
		return Task.CompletedTask;
	}

	// Exactly one value, equal to the scheme and host (with the port) of this request.
	private static bool IsOwnOrigin(HttpRequest request, StringValues origins)
		=> origins.Count == 1 && string.Equals(origins[0], $"{request.Scheme}://{request.Host.ToUriComponent()}", StringComparison.OrdinalIgnoreCase);
}
