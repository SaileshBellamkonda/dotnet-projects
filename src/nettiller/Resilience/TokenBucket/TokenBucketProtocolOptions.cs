// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.TokenBucket;

/// <summary>
/// The buckets of endpoint protocols that have a size or a rate of their own.
/// </summary>
/// <remarks>
/// <para>
/// These settings are a type of their own, apart from <see cref="TokenBucketOptions"/>, so that a host which binds those from configuration does not meet the experimental diagnostic. <see cref="TokenBucketBuilderExtensions.AddTokenBucket"/> registers them with their validation at
/// the start of the host. A host sets them with <c>services.Configure&lt;TokenBucketProtocolOptions&gt;(...)</c>, from code or from a section it chooses. They are read once, when the guard is first used.
/// </para>
/// </remarks>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class TokenBucketProtocolOptions
{
	/// <summary>Gets the size and the rate of the buckets of endpoint protocols that have their own.</summary>
	/// <value>
	/// A dictionary by protocol key, compared without regard to case, empty by default. A protocol without an entry has buckets of the size and the rate of <see cref="TokenBucketOptions.Burst"/> and <see cref="TokenBucketOptions.RefillInterval"/>. An entry has no effect on a
	/// command-line attempt, which names no protocol. Every bucket, of every protocol, counts toward <see cref="TokenBucketOptions.MaxKeys"/>.
	/// </value>
	public IDictionary<string, TokenBucketProtocolLimit> PerProtocol { get; } = new Dictionary<string, TokenBucketProtocolLimit>(StringComparer.OrdinalIgnoreCase);
}
