// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Sessions;

/// <summary>
/// A shell or command that runs on a server.
/// </summary>
/// <remarks>
/// <para>
/// Input is written to the channel's <see cref="ISshDuplex.Stream"/>, output read from it, and errors from the extended
/// data stream of <see cref="SshExtendedDataTypes.STANDARD_ERROR"/>, which was asked for before the start. Both are
/// read while the program runs, or it can stall. Disposing it closes the channel.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.5, 6.7, 6.9 and 6.10; RFC 4335 section 3.
/// </para>
/// </remarks>
public interface ISshRemoteProgram : IAsyncDisposable
{
	/// <summary>Gets the channel of the program.</summary>
	/// <value>All data the server sent before closing can still be read after the program ended.</value>
	ISshChannel Channel { get; }

	/// <summary>Gets the end of the program.</summary>
	/// <value>
	/// A task that completes when the channel closed and returns how the program ended, with nothing set when the server
	/// did not say. It faults with <see cref="SshDisconnectedException"/> when the connection was lost, after which the
	/// program may or may not have run to its end.
	/// </value>
	Task<SshSessionExit> Completion { get; }

	/// <summary>Tells the server that the terminal window changed size.</summary>
	/// <param name="size">The new size.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the request is accepted for sending.</returns>
	ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default);

	/// <summary>Sends a signal.</summary>
	/// <param name="signalName">The name without <c>SIG</c>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the request is accepted for sending.</returns>
	ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default);

	/// <summary>Asks for a break.</summary>
	/// <param name="length">How long; <see cref="TimeSpan.Zero"/> for the device's default.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the server did a break.</returns>
	ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default);
}
