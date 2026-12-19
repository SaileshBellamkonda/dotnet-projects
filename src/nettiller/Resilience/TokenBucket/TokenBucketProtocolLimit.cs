// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.TokenBucket;

/// <summary>
/// The size and the rate of the buckets of one endpoint protocol (<see cref="TokenBucketProtocolOptions.PerProtocol"/>). A setting that is not set is the one of <see cref="TokenBucketOptions"/>.
/// </summary>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class TokenBucketProtocolLimit
{
	/// <summary>Gets or sets how many attempts a device may make at once over the protocol.</summary>
	/// <value>From 1 to 1000, or <see langword="null"/> (the default) for <see cref="TokenBucketOptions.Burst"/>.</value>
	public int? Burst { get; set; }

	/// <summary>Gets or sets the time in which one attempt of the allowance of the protocol comes back.</summary>
	/// <value>From one millisecond to one hour, or <see langword="null"/> (the default) for <see cref="TokenBucketOptions.RefillInterval"/>.</value>
	public TimeSpan? RefillInterval { get; set; }
}
