// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Automation;

/// <summary>
/// Runs scripts that wait for prompts on a channel and answer them.
/// </summary>
/// <remarks>
/// <para>
/// It works on the text of the output with control functions removed and does not emulate a screen. It reads the channel
/// while a script runs, and keeps what one script did not match for the next one.
/// </para>
/// <para>
/// Specification: Ecma-48 (5th edition) section 5.4, at
/// <see href="https://ecma-international.org/publications-and-standards/standards/ecma-48/"/>.
/// </para>
/// </remarks>
public sealed class SshAutomation
{
	/// <summary>Creates the automation of a channel.</summary>
	/// <param name="channel">The channel of a shell or command, which the caller owns.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <param name="timeProvider">The clock of the time limits, or <see langword="null"/> for the system's.</param>
	/// <param name="logger">The log, which gets no secret answer, or <see langword="null"/> to log nothing.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="channel"/> is <see langword="null"/>.</exception>
	public SshAutomation(ISshChannel channel, SshAutomationOptions? options = null, TimeProvider? timeProvider = null, ILogger? logger = null) =>
		throw new NotImplementedException();

	/// <summary>Runs the steps of a script in their order.</summary>
	/// <param name="steps">The steps.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Nothing is sent once it is
	/// cancelled.
	/// </param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what the script saw.</returns>
	/// <exception cref="ArgumentException">Thrown when a step waits for both a text and a pattern.</exception>
	/// <exception cref="InvalidOperationException">Thrown when another script of this instance is running.</exception>
	/// <exception cref="SshAutomationException">Thrown when a step fails.</exception>
	public Task<SshAutomationResult> RunAsync(IReadOnlyList<SshAutomationStep> steps, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
