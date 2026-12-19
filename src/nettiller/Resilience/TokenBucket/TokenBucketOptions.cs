// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.TokenBucket;

/// <summary>
/// The settings of the token bucket that limits how often a connection to a device is attempted: how many attempts are allowed at once, how fast the allowance comes back, how many devices are tracked, and how a device is assigned to a site.
/// </summary>
/// <remarks>
/// <para>
/// The options belong to the whole container (the options without a name). <see cref="TokenBucketBuilderExtensions.AddTokenBucket"/> registers them with their validation at the start of the host, <see cref="TokenBucketBuilderExtensions.UpdateTokenBucket"/> changes them from code,
/// and a host can bind them from configuration with <c>services.Configure&lt;TokenBucketOptions&gt;(section)</c>. They are read once, when the guard is first used; a change after that is not seen. An invalid value fails the validation, at application start, with a message that names
/// the option and its limits and never the value.
/// </para>
/// <para>
/// <b>The defaults.</b> A bucket holds <see cref="Burst"/> attempts (five), and one attempt comes back every <see cref="RefillInterval"/> (one second): a device that is connected to now and then is never held back, and a loop that connects again and again is held to one attempt a
/// second after its first five. Up to <see cref="MaxKeys"/> (ten thousand) buckets are kept. These values are chosen without being asked for: they are a starting point that
/// a host replaces for its own devices and its own policy for logins.
/// </para>
/// <para>
/// <b>The key.</b> A bucket belongs to a credential domain, a site and a device: two devices never share a bucket, one device reached through two credential domains has a bucket in each, and a device that two sites name the same (the same device key) has one bucket for each site. An attempt over
/// an endpoint protocol takes from a bucket of that protocol, beside the one of the command line, so that polling over one protocol cannot use up the attempts of another (<c>TokenBucketProtocolOptions</c>, which is experimental, gives a protocol a size and a rate of its own). A device
/// is the identity of the target as the client resolved it (<see cref="PolicyContext.Identity"/>: the device key, else <c>host:port</c>) and is compared without regard to case, as is the site; the credential domain is compared exactly. The identity is not made canonical: the same machine
/// reached by its name, by its address, under an alias or under another device key has a bucket for each of them. The site is not a part of the attempt: the host says how to find it (<see cref="SiteOf"/>), and without it every device has no site.
/// </para>
/// <para>
/// <b>What the guard does not do.</b> A bucket limits the attempts for one device and nothing more: it does not limit a site, a credential domain or the client as a whole, because two devices never share a bucket, so a host with many devices is limited device by device and not in total.
/// The bucket of a device is shared by every caller of it, so any caller that connects to a device in a loop can use up the attempts of the others (that is what the limit is for, and no caller has a budget of its own). Every attempt is one token, so the repeats of the connect retry use tokens as
/// well; an attempt that is refused uses none, and an attempt that a later guard refused gives its token back (<see cref="ConnectionAttemptResult.NotAttempted"/>), which is the only outcome that does: an attempt that connected, that failed, or that the caller canceled keeps its token, a cancellation
/// included, because the outcome does not say whether the device was contacted. A session that the pool hands out again is not a connect, so it is never limited. The state is kept in memory by the process: a restart, and every other process, starts with full buckets, so the guard is not a limit that
/// holds across processes. It protects a device from a loop that connects in a hurry, not from a caller that is allowed to connect.
/// </para>
/// <para>
/// <b>The refund.</b> The token that is given back goes to the bucket of the key that the site function and the attempt give when the attempt ends, not to a record of the attempt: that each attempt is reported once is a promise of the connection guards of NetTiller.Core, which this guard relies on, and a
/// report that came twice would give a second token back, up to the burst.
/// </para>
/// </remarks>
public sealed class TokenBucketOptions
{
	/// <summary>The largest <see cref="Burst"/> that is valid.</summary>
	internal const int MAX_BURST = 1000;

	/// <summary>The largest <see cref="MaxKeys"/> that is valid.</summary>
	internal const int MAX_KEYS_LIMIT = 1_000_000;

	/// <summary>The shortest <see cref="RefillInterval"/> that is valid.</summary>
	internal static readonly TimeSpan MinRefillInterval = TimeSpan.FromMilliseconds(1);

	/// <summary>The longest <see cref="RefillInterval"/> that is valid.</summary>
	internal static readonly TimeSpan MaxRefillInterval = TimeSpan.FromHours(1);

	/// <summary>Gets or sets how many attempts a device may make at once: the size of its bucket, which starts full.</summary>
	/// <value>From 1 to 1000. The default is 5. A burst of one allows one attempt and then waits for the allowance to come back.</value>
	public int Burst { get; set; } = 5;

	/// <summary>Gets or sets the time in which one attempt of the allowance comes back, up to <see cref="Burst"/>.</summary>
	/// <value>From one millisecond to one hour. The default is one second: a device that has used its burst may make one more attempt every second. The allowance comes back one whole attempt at a time, as the clock of the container passes this time.</value>
	public TimeSpan RefillInterval { get; set; } = TimeSpan.FromSeconds(1);

	/// <summary>Gets or sets the most buckets that are kept at once.</summary>
	/// <value>
	/// From 1 to 1000000. The default is 10000. When the table is full, a bucket that is full again is dropped to make room (it is the same as a bucket that was never made); when no bucket is full, the attempt for a device that has no bucket is refused as <c>ratelimit.saturated</c> until one is,
	/// and a bucket that is not full is never dropped. <b>Sizing:</b> a bucket that was used up stays until it is full again, which takes up to <see cref="Burst"/> times <see cref="RefillInterval"/> (the burst and the interval at their largest make forty days), so choose a number that is larger than
	/// the number of devices that are connected to within that time, or the devices that come after them are refused. While no bucket can be full yet, a device that has none is refused at once, without a search of the table.
	/// </value>
	public int MaxKeys { get; set; } = 10_000;

	/// <summary>Gets or sets how the site of an attempt is found.</summary>
	/// <value>
	/// A function that gets the context of the call (the host, the identity of the device, its type and the credential domain) and returns the name of the site, or <see langword="null"/> or an empty text for a device that has none; <see langword="null"/> by default, so no device has a site.
	/// A function cannot be bound from configuration: set it in code. An empty text and white space are no site. It runs for every attempt, and again when the attempt ends (to find the bucket that a token goes back to), so it must be quick, free of effects, and give the same answer for the same
	/// context every time: a function that answers differently the second time gives the token back to another bucket than it was taken from, and one that answers something new for every call (a time, a counter, a random value) gives every attempt a bucket of its own, so it limits nothing and fills the table.
	/// A function that throws makes the attempt be refused as <c>ratelimit.failed</c>, with fixed text.
	/// </value>
	public Func<PolicyContext, string?>? SiteOf { get; set; }
}
