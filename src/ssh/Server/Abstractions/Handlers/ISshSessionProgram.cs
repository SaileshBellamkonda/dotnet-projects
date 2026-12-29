// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// A program that runs in a session.
/// </summary>
/// <remarks>
/// <para>
/// Disposing it ends the program when it still runs, which happens when the channel or the connection ends first. The
/// libraries call its members one at a time.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.7, 6.9 and 6.10; RFC 4335 section 3.
/// </para>
/// </remarks>
public interface ISshSessionProgram : IAsyncDisposable
{
	/// <summary>Gets the end of the program.</summary>
	/// <value>
	/// A task that returns how it ended. The program has written all its output to the channel by then. A faulted task
	/// closes the channel without an exit status.
	/// </value>
	Task<SshSessionExit> Completion { get; }

	/// <summary>Tells the program that the terminal window changed size.</summary>
	/// <param name="size">The new size.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the program knows.</returns>
	/// <remarks>It is not called for a session without a pseudo-terminal.</remarks>
	ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default);

	/// <summary>Delivers a signal. A signal the system does not have is ignored.</summary>
	/// <param name="signalName">The name without <c>SIG</c>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the signal is delivered.</returns>
	ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default);

	/// <summary>Sends a break.</summary>
	/// <param name="length">
	/// How long, from 500 milliseconds to 3 seconds; <see cref="TimeSpan.Zero"/> for the device's default.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when a break of some kind was done.</returns>
	ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default);
}
