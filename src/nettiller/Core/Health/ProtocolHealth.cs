// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// What the operation runner has done with one endpoint protocol in this process. The numbers hold no host, user or device text.
/// </summary>
/// <param name="Protocol">The key of the protocol, or <c>other</c> for the protocols beyond the first 32 that were counted.</param>
/// <param name="ActiveEndpoints">The endpoint leases that callers hold now.</param>
/// <param name="ActiveStreams">The streams that are open now. Nothing opens a stream yet, so it is zero.</param>
/// <param name="Operations">The typed operations that ended since the process started, dry runs included and refusals by a command policy left out.</param>
/// <param name="Failures">The operations of <paramref name="Operations"/> that failed, canceled ones included.</param>
/// <param name="ConnectFailures">The connect steps that failed since the process started: of an open, of a connection test and of a one-shot operation.</param>
/// <param name="LastSuccess">When an operation, an open or a connection test last succeeded, or <see langword="null"/>.</param>
/// <param name="LastFailure">
/// When one last failed, or <see langword="null"/>. A cancellation, a busy device and an unsupported request say nothing about whether the protocol works, so they do not count here, nor in the window.
/// </param>
[Experimental("GBNP0003", Message = "The per-protocol health is experimental: no protocol package feeds it yet and it may change in a minor release.")]
public sealed record ProtocolHealth(
	string Protocol,
	int ActiveEndpoints,
	int ActiveStreams,
	long Operations,
	long Failures,
	long ConnectFailures,
	DateTimeOffset? LastSuccess,
	DateTimeOffset? LastFailure)
{
	/// <summary>Gets the calls (operations, opens and connection tests) that succeeded or failed within the window of the snapshot, without those that say nothing about the protocol (see <see cref="LastFailure"/>).</summary>
	/// <value>A count.</value>
	public long CallsWithin { get; init; }

	/// <summary>Gets the calls of <see cref="CallsWithin"/> that failed.</summary>
	/// <value>A count.</value>
	public long FailedCallsWithin { get; init; }
}
