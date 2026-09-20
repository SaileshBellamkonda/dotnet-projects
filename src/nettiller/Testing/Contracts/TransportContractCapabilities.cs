// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The optional behaviours of a transport, stated by its harness. Every flag defaults to the behaviour of a transport on a real connection; an implementation clears the flags that do not hold.
/// </summary>
public sealed class TransportContractCapabilities
{
	/// <summary>Gets whether a wait for data blocks in real time until data arrives or the timeout elapses.</summary>
	/// <value><see langword="true"/> by default. A transport that advances a fake clock instead of waiting (the scripted double) returns from every wait at once, so a scenario cannot hold a wait pending or cancel it while it runs.</value>
	public bool WaitsInRealTime { get; init; } = true;

	/// <summary>Gets whether the peer can send bytes of its own choice, in pieces that split a character.</summary>
	/// <value><see langword="true"/> by default. A text-level double has no decoder, so it clears the flag.</value>
	public bool SupportsBinaryInput { get; init; } = true;

	/// <summary>Gets whether the transport bounds the text it holds for a reader that does not keep up, at <see cref="TransportContractOptions.MaxBufferedChars"/>.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool BoundsBufferedOutput { get; init; } = true;

	/// <summary>Gets whether the transport implements <see cref="IAbortableTransport"/>.</summary>
	/// <value><see langword="true"/> by default. The scenarios check that the flag and the interface agree.</value>
	public bool IsAbortable { get; init; } = true;

	/// <summary>Gets whether the peer can stop reading so that a large write blocks.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool SupportsStalledPeer { get; init; } = true;

	/// <summary>Gets whether one reader and one writer may use the transport at the same time, and several writers at once.</summary>
	/// <value><see langword="true"/> by default. The interface only promises a single reader and writer driven one operation at a time; the carriers of the packages are built for more.</value>
	public bool SupportsConcurrentUse { get; init; } = true;

	/// <summary>Gets whether the transport writes each line feed that is not preceded by a carriage return as a carriage return and a line feed, the end of line of the network virtual terminal.</summary>
	/// <value><see langword="false"/> by default: the text a scenario writes reaches the device as it was written. A transport that ends lines itself (the Telnet transport) sets the flag, and the scenarios then expect the device to receive each bare line feed as a carriage return and a line feed; every other character arrives as it was written.</value>
	public bool EndsLinesWithCarriageReturn { get; init; }

	/// <summary>Gets the longest time that disposing the transport may take: the close limit the harness opened it with.</summary>
	/// <value>Five seconds by default; the scenarios allow a margin on top.</value>
	public TimeSpan CloseBound { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets the test for the exception that a write fails with once the transport is closed.</summary>
	/// <value>
	/// Accepts <see cref="DeviceConnectionException"/> and <see cref="ObjectDisposedException"/> by default. The contract names <see cref="DeviceConnectionException"/> only for a transport that was aborted
	/// (<see cref="IAbortableTransport"/>); for a closed or disposed transport it is silent, so a harness widens the test to what its implementation throws, and the difference is a finding.
	/// </value>
	public Func<Exception, bool> IsWriteAfterCloseFailure { get; init; } = static failure => failure is DeviceConnectionException or ObjectDisposedException;
}
