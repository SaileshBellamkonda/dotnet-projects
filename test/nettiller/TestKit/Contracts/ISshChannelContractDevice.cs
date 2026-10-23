// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The device behind a channel provider, as the scenarios address it: the command lines it understands, written for its remote shell, and the network it can reach.
/// </summary>
/// <remarks>
/// <para>
/// Each member returns the command line that makes the device behave in the way the member describes, so the scenarios do not depend on the shell or on the server software: an in-process
/// server understands a few words, a real server runs a shell. A command whose behaviour the device cannot provide is <see langword="null"/>, and the scenario that needs it ends as not
/// applicable.
/// </para>
/// </remarks>
public interface ISshChannelContractDevice
{
	/// <summary>Gets the command that never ends by itself: it prints <c>started</c> and a line feed, then runs until its channel is closed or its standard input ends.</summary>
	/// <value>The command line.</value>
	string HoldCommand { get; }

	/// <summary>Gets the command that copies its standard input to its standard output until the input ends, then exits with status zero.</summary>
	/// <value>The command line.</value>
	string CatCommand { get; }

	/// <summary>Gets the number of channel requests that have reached the device, the interactive shell included.</summary>
	/// <value>A count that only grows, or <see langword="null"/> when the device cannot count them.</value>
	int? ChannelRequestsSeen { get; }

	/// <summary>Gets a target on the device's side of the network where nothing listens, so that a connection to it is refused.</summary>
	/// <value>The target.</value>
	SshChannelTarget RefusedTarget { get; }

	/// <summary>Gets the command that prints a text and a line feed to its standard output and exits with status zero.</summary>
	/// <param name="text">The text; letters, digits, spaces and hyphens only.</param>
	/// <returns>The command line.</returns>
	string EchoCommand(string text);

	/// <summary>Gets the command that prints nothing and exits with a status.</summary>
	/// <param name="status">The exit status, from 1 to 255.</param>
	/// <returns>The command line.</returns>
	string ExitCommand(int status);

	/// <summary>Gets the command that prints a number of bytes to its standard output as fast as it can, without waiting for anybody to read, and then ends.</summary>
	/// <param name="bytes">The number of bytes.</param>
	/// <returns>The command line.</returns>
	string FloodCommand(int bytes);

	/// <summary>Gets the command that prints <c>out-text</c> and a line feed to its standard output, <c>err-text</c> and a line feed to its standard error, and exits with a status.</summary>
	/// <param name="status">The exit status.</param>
	/// <returns>The command line, or <see langword="null"/> when the device has no separate standard error.</returns>
	string? OutputAndErrorCommand(int status);

	/// <summary>Gets the command that ends by a signal.</summary>
	/// <param name="signal">The signal, without the <c>SIG</c> prefix, for example <c>TERM</c>.</param>
	/// <returns>The command line, or <see langword="null"/> when the device cannot report the signal that ended a command.</returns>
	string? SignalCommand(string signal);

	/// <summary>Starts a TCP service on the device's side of the network that echoes every byte it receives and ends the connection when the sender ends it.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns where the service listens, or <see langword="null"/> when the device cannot offer one.</returns>
	ValueTask<SshChannelTarget?> StartTcpEchoServiceAsync(CancellationToken cancellationToken);
}
