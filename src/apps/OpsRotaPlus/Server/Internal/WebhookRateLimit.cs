// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Apps.OpsRotaPlus.Server.Internal;

/// <summary>Limits the deliveries of one address, so that one sender cannot keep the database from the others.</summary>
internal static class WebhookRateLimit
{
	/// <summary>Adds the limiter of the webhook routes; every other route passes.</summary>
	/// <remarks>
	/// Over the limit the answer is 503 and not 429: senders send a delivery again after a server error, and some give it up
	/// after a 429. Behind a proxy every sender has its address unless forwarded headers are configured.
	/// </remarks>
	public static IServiceCollection AddWebhookRateLimit(this IServiceCollection services, string routePrefix, int requestsPerMinute)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(requestsPerMinute, 1);
		PathString prefix = new(routePrefix.TrimEnd('/'));

		return services.AddRateLimiter(limiter =>
		{
			limiter.RejectionStatusCode = StatusCodes.Status503ServiceUnavailable;
			limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
				context.Request.Path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase)
					&& context.Request.Path.Value?.Contains("/webhooks/", StringComparison.OrdinalIgnoreCase) == true
					? RateLimitPartition.GetFixedWindowLimiter(
						Partition(context.Connection.RemoteIpAddress),
						_ => new FixedWindowRateLimiterOptions { PermitLimit = requestsPerMinute, Window = TimeSpan.FromMinutes(1) })
					: RateLimitPartition.GetNoLimiter(string.Empty));
		});
	}

	// One client holds a whole IPv6 /64.
	private static string Partition(IPAddress? address)
	{
		if (address is not { AddressFamily: AddressFamily.InterNetworkV6, IsIPv4MappedToIPv6: false })
		{
			return address?.ToString() ?? "unknown";
		}

		byte[] bytes = address.GetAddressBytes();
		bytes.AsSpan(8).Clear();
		return new IPAddress(bytes).ToString();
	}
}
