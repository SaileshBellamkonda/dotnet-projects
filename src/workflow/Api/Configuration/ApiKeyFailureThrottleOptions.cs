// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>
/// Configures the throttle that slows the guessing of API keys: it counts the keys that matched nothing, per client address and per key prefix.
/// </summary>
/// <remarks>
/// <para>
/// Only a presented key that matched no configured key and no registered key counts as a failure; a key that matched is never counted. After a limit is reached, further <c>X-API-Key</c> requests of that address
/// (or with that key prefix) are answered with <c>429 Too Many Requests</c> and a <c>Retry-After</c> header until the oldest counted failure leaves the sliding <see cref="Window"/>. A throttled caller is refused
/// before any comparison or lookup, a valid key included.
/// </para>
/// <para>
/// The counters are held in memory, per process, and are bounded by <see cref="MaxTrackedEntries"/>. A throttle that runs behind a reverse proxy sees the address of the proxy unless the host trusts the forwarded headers
/// of that proxy (<c>UseForwardedHeaders</c> with <c>KnownProxies</c> or <c>KnownNetworks</c>): configure that, or every caller shares one address. The throttle never stores or logs a character of a presented key.
/// </para>
/// </remarks>
public sealed class ApiKeyFailureThrottleOptions
{
	/// <summary>Gets or sets whether the throttle is on.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool Enabled { get; set; } = true;

	/// <summary>Gets or sets how many failures one client address may have within <see cref="Window"/> before it is blocked.</summary>
	/// <value>A count above zero; 10 by default. An IPv6 address counts as its /64 prefix.</value>
	public int MaxFailuresPerAddress { get; set; } = 10;

	/// <summary>Gets or sets how many failures one key prefix may have within <see cref="Window"/> before it is blocked for every address.</summary>
	/// <value>A count above zero; 50 by default.</value>
	public int MaxFailuresPerKeyPrefix { get; set; } = 50;

	/// <summary>Gets or sets the length of the sliding window, and the base of the <c>Retry-After</c> delay.</summary>
	/// <value>A time span above zero and at most one hour; one minute by default.</value>
	public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets or sets how many leading characters of a presented key name it for the per-prefix count.</summary>
	/// <value>A count above zero; 16 by default: a key issued by the PostgreSQL key store is <c>wfk_</c>, a 12-character public id, <c>_</c> and the secret, so 16 characters name the key and reveal none of its secret. A shorter key uses the whole key.</value>
	public int KeyPrefixLength { get; set; } = 16;

	/// <summary>Gets or sets the most counters the throttle holds in memory.</summary>
	/// <value>A count above zero; 10000 by default. When the bound is reached the expired counters are dropped first, then the least recently updated ones.</value>
	public int MaxTrackedEntries { get; set; } = 10000;
}
