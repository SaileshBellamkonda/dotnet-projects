// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// The settings of the pools of the endpoint protocols of a credential domain.
/// </summary>
/// <remarks>
/// <para>
/// The options of a credential domain are named after its service key. A domain that was added from a configuration section reads them from the <c>Endpoints</c> subsection of that section.
/// </para>
/// </remarks>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class EndpointPoolOptions
{
	internal const string SECTION_NAME = "Endpoints";

	/// <summary>Gets the capacity of the pool of an endpoint protocol, by the key of the protocol.</summary>
	/// <value>A map that compares the keys ignoring case; empty by default. Each value is at least 1. A protocol without an entry has the default capacity of its descriptor. It does not apply to the session pool.</value>
	/// <remarks>A shared lease store fixes the capacity of a key with the first live claim: two processes that are configured differently get the capacity of the first one until its rows expire.</remarks>
	public IDictionary<string, int> Capacity { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets how long an endpoint lease that is kept for reuse may stay idle.</summary>
	/// <value>From one second to 24 hours; one minute by default.</value>
	public TimeSpan PoolIdleTimeout { get; set; } = TimeSpan.FromMinutes(1);
}
