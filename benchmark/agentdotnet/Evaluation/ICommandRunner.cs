// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Runs a command and measures it.
/// </summary>
internal interface ICommandRunner
{
	/// <summary>
	/// Runs a command to its end.
	/// </summary>
	/// <param name="command">The program followed by its arguments; must not be empty.</param>
	/// <param name="workingDirectory">The directory the command runs in.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome of the command.</returns>
	Task<CommandResult> RunAsync(IReadOnlyList<string> command, string workingDirectory, CancellationToken cancellationToken = default);
}
