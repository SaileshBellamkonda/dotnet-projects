// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an endpoint protocol and its harness can do. A scenario that needs something they cannot do is reported as not applicable.
/// </summary>
[Experimental("GBNP0003", Message = "The endpoint test kit is experimental and may change in a minor release.")]
public sealed class EndpointContractCapabilities
{
	/// <summary>Gets a value indicating whether the harness can cut the leases that are open. The default is <see langword="true"/>.</summary>
	public bool CanLoseLeases { get; init; } = true;

	/// <summary>Gets a value indicating whether the harness can make the lease store fail. The default is <see langword="true"/>.</summary>
	public bool CanFailLeaseStore { get; init; } = true;

	/// <summary>Gets a value indicating whether a connection of the protocol can be kept for the next call. The default is <see langword="true"/>.</summary>
	public bool SupportsReuse { get; init; } = true;

	/// <summary>
	/// Gets a value indicating whether the host of the harness records the messages of its operations: the transcript sink of the recording sinks is registered.
	/// </summary>
	public bool RecordsTranscripts { get; init; } = true;

	/// <summary>Gets a value indicating whether the protocol has long-lived operations that stream events. The default is <see langword="false"/>.</summary>
	/// <value><see langword="true"/> runs the stream scenarios; <see langword="false"/> reports them as not applicable.</value>
	public bool SupportsStreams { get; init; }
}
