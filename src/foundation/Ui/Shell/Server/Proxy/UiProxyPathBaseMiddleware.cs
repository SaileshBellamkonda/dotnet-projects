// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Ui.Shell.Server.Proxy;

/// <summary>
/// Takes the configured path prefix of a host that a proxy serves under a prefix, once however the prefix arrives.
/// </summary>
/// <remarks>
/// <para>
/// A proxy that keeps the prefix in the path and also sends <c>X-Forwarded-Prefix</c> leaves a request whose path base,
/// set from the header, already is the prefix. The framework's <c>UsePathBase</c> would append the configured prefix again
/// (<c>/app001/app001</c>). This middleware strips the prefix from the path and leaves a path base that equals it alone.
/// </para>
/// <para>
/// With the prefix <c>p</c>: a path that starts with <c>p</c> at a segment boundary, ignoring case, loses it, and the path
/// base becomes <c>p</c> when it was empty, stays <c>p</c> when the header supplied it, and otherwise gains <c>p</c>
/// (an outer prefix of a first proxy, then this one). Any other path passes unchanged, so <c>/app001x</c> is not
/// <c>/app001</c>. The path and the path base are restored after the rest of the pipeline, as <c>UsePathBase</c> does.
/// </para>
/// </remarks>
internal sealed class UiProxyPathBaseMiddleware
{
	private readonly RequestDelegate _next;
	private readonly PathString _pathBase;

	/// <summary>
	/// Initializes the middleware.
	/// </summary>
	/// <param name="next">The rest of the pipeline.</param>
	/// <param name="pathBase">The configured prefix; it has a value, starts with <c>/</c> and does not end with it.</param>
	public UiProxyPathBaseMiddleware(RequestDelegate next, PathString pathBase)
	{
		ArgumentNullException.ThrowIfNull(next);

		if (!pathBase.HasValue)
		{
			throw new ArgumentException("The prefix is empty.", nameof(pathBase));
		}

		_next = next;
		_pathBase = pathBase;
	}

	/// <summary>
	/// Handles one request.
	/// </summary>
	/// <param name="context">The request.</param>
	/// <returns>A <see cref="Task"/> that completes when the rest of the pipeline has.</returns>
	public async Task InvokeAsync(HttpContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		PathString originalPath = context.Request.Path;
		PathString originalPathBase = context.Request.PathBase;

		if (!originalPath.StartsWithSegments(_pathBase, StringComparison.OrdinalIgnoreCase, out PathString matched, out PathString remaining))
		{
			await _next(context).ConfigureAwait(false);
			return;
		}

		// The header already supplied this prefix: it is not added a second time.
		context.Request.PathBase = originalPathBase.Equals(_pathBase, StringComparison.OrdinalIgnoreCase) ? originalPathBase : originalPathBase.Add(matched);
		context.Request.Path = remaining;

		try
		{
			await _next(context).ConfigureAwait(false);
		}
		finally
		{
			context.Request.Path = originalPath;
			context.Request.PathBase = originalPathBase;
		}
	}
}
