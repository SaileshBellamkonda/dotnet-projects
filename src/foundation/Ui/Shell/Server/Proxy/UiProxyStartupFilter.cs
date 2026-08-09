// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace GoldBull.Ui.Shell.Server.Proxy;

/// <summary>
/// Puts the forwarded headers of the trusted proxies first in the pipeline of a shell host.
/// </summary>
/// <remarks>
/// <para>
/// A start-up filter runs before everything the host's own <c>Program.cs</c> adds, so the forwarded scheme, host and prefix
/// are in place before the HTTPS redirection, the exception handling and the routing, in every host that calls
/// <c>AddUiShellServer</c>. The configured path prefix (<see cref="UiProxyPathBaseMiddleware"/>) follows the forwarded headers.
/// <c>MapUiShellServer</c> itself would be too late: a host redirects to HTTPS before it.
/// </para>
/// </remarks>
internal sealed class UiProxyStartupFilter : IStartupFilter
{
	private readonly ForwardedHeadersOptions? _forwardedHeaders;
	private readonly PathString _pathBase;

	/// <summary>
	/// Initializes the filter.
	/// </summary>
	/// <param name="proxy">The proxy settings; already checked.</param>
	public UiProxyStartupFilter(UiProxyOptions proxy)
	{
		ArgumentNullException.ThrowIfNull(proxy);

		_forwardedHeaders = proxy.ToForwardedHeadersOptions();
		_pathBase = string.IsNullOrEmpty(proxy.PathBase) ? PathString.Empty : new PathString(proxy.PathBase);
	}

	/// <inheritdoc/>
	public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
	{
		ArgumentNullException.ThrowIfNull(next);

		return builder =>
		{
			if (_forwardedHeaders is not null)
			{
				// Records what the headers add to the path base, which the framework's middleware does not say.
				builder.Use(static (context, next) =>
				{
					context.Features.Set(UiForwardedPrefix.Begin(context.Request.PathBase));
					return next(context);
				});
				builder.UseForwardedHeaders(_forwardedHeaders);
				builder.Use(static (context, next) =>
				{
					if (context.Features.Get<UiForwardedPrefix>() is { } forwarded)
					{
						// A trusted proxy may pass on what its client sent: a value that is no path prefix is ignored, as
						// every redirect is built on the path base.
						PathString supplied = context.Request.PathBase;

						if (!supplied.Equals(forwarded.Before, StringComparison.Ordinal) && supplied.HasValue && !UiProxyOptions.IsPathPrefix(supplied.Value!))
						{
							context.Request.PathBase = forwarded.Before;
						}

						forwarded.Complete(context.Request.PathBase);
					}

					return next(context);
				});
			}

			// After the forwarded headers, so that a prefix the header supplied is known when the configured one is taken.
			if (_pathBase.HasValue)
			{
				builder.UseMiddleware<UiProxyPathBaseMiddleware>(_pathBase);
			}

			next(builder);
		};
	}
}
