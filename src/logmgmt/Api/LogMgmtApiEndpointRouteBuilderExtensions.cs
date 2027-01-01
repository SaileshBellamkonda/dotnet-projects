// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.LogMgmt.Api;

/// <summary>Maps the routes of the log API.</summary>
public static class LogMgmtApiEndpointRouteBuilderExtensions
{
	/// <summary>Maps the routes under <c>/logmgmt/v1</c>. The hold and partition routes exist only with an <see cref="ILogRetentionStore"/>, the export route only with a destination and an <see cref="ILogExportStore"/>.</summary>
	/// <param name="endpoints">The endpoints of the application.</param>
	/// <returns>The group of the routes, for a host that adds rate limiting or CORS to them.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoints"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown when no <see cref="ILogQueryAuthorizer"/>, <see cref="ILogQueryRepository"/> or <see cref="ILogQueryAuditStore"/>
	/// is registered. Reading leaks data, so there is no default.
	/// </exception>
	public static RouteGroupBuilder MapLogMgmtApi(this IEndpointRouteBuilder endpoints)
	{
		ArgumentNullException.ThrowIfNull(endpoints);

		// Asked whether they are registered, not resolved: they may be scoped.
		IServiceProviderIsService registered = endpoints.ServiceProvider.GetRequiredService<IServiceProviderIsService>();
		foreach (System.Type service in new[] { typeof(ILogQueryAuthorizer), typeof(ILogQueryRepository), typeof(ILogQueryAuditStore) })
		{
			if (!registered.IsService(service))
			{
				throw new InvalidOperationException($"The log API needs a registered {service.Name}.");
			}
		}

		RouteGroupBuilder group = endpoints.MapGroup("/logmgmt/v1").RequireAuthorization(LogMgmtApiPolicyNames.READ);
		// Entries and cursors are for the caller alone.
		_ = group.AddEndpointFilter(static (context, next) =>
		{
			context.HttpContext.Response.Headers.CacheControl = "no-store";

			return next(context);
		});
		LogSearchEndpoints.Map(group);
		// Optional: a host without a retention store has no holds to offer.
		if (registered.IsService(typeof(ILogRetentionStore)))
		{
			LogHoldEndpoints.Map(group);
		}

		// Optional: a host without a destination or a store does not export.
		if (registered.IsService(typeof(ILogExporter)) && registered.IsService(typeof(ILogExportStore)))
		{
			LogExportEndpoints.Map(group);
		}

		return group;
	}
}
