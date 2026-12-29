// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;

namespace GoldBull.OpsRotaPlus.Api.Internal;

// Limits the anonymous link: first per address, so that one caller cannot use up the limit of everybody, then in total.
internal sealed class AcknowledgeRateLimiter : IDisposable
{
	private const int IPV6_NETWORK_BYTES = 8;

	private static readonly TimeSpan _window = TimeSpan.FromMinutes(1);

	private readonly PartitionedRateLimiter<HttpContext> _perAddress;

	private readonly PartitionedRateLimiter<HttpContext> _total;

	private readonly PartitionedRateLimiter<HttpContext> _both;

	public AcknowledgeRateLimiter(OpsRotaPlusApiOptions options)
	{
		_perAddress = PartitionedRateLimiter.Create<HttpContext, string>(context => RateLimitPartition.GetFixedWindowLimiter(
			Caller(context.Connection.RemoteIpAddress),
			_ => Limit(options.AcknowledgeRequestsPerAddressPerMinute)));
		_total = PartitionedRateLimiter.Create<HttpContext, string>(_ => RateLimitPartition.GetFixedWindowLimiter(
			string.Empty,
			_ => Limit(options.AcknowledgeRequestsPerMinute)));
		_both = PartitionedRateLimiter.CreateChained(_perAddress, _total);
	}

	public RateLimitLease Acquire(HttpContext context) => _both.AttemptAcquire(context);

	public void Dispose()
	{
		_both.Dispose();
		_perAddress.Dispose();
		_total.Dispose();
	}

	private static FixedWindowRateLimiterOptions Limit(int permits)
		=> new() { PermitLimit = permits, Window = _window, QueueLimit = 0 };

	// An IPv6 subscriber owns a whole /64, so the network is the caller there.
	private static string Caller(IPAddress? address)
	{
		if (address is null)
		{
			return string.Empty;
		}

		if (address.IsIPv4MappedToIPv6)
		{
			address = address.MapToIPv4();
		}

		return address.AddressFamily == AddressFamily.InterNetworkV6
			? Convert.ToHexString(address.GetAddressBytes(), 0, IPV6_NETWORK_BYTES)
			: address.ToString();
	}
}
