// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Runs nothing: records each command and answers with what the test gives.
/// </summary>
/// <param name="respond">Gives the result of a command.</param>
internal sealed class FakeCommandRunner(Func<IReadOnlyList<string>, CommandResult> respond) : ICommandRunner
{
	/// <summary>
	/// The commands in the order they were run.
	/// </summary>
	public List<string> Commands { get; } = [];

	/// <inheritdoc />
	public Task<CommandResult> RunAsync(IReadOnlyList<string> command, string workingDirectory, CancellationToken cancellationToken = default)
	{
		Commands.Add(string.Join(' ', command));
		return Task.FromResult(command[0] == "git"
			? new CommandResult(0, TimeSpan.Zero, 41, 1, "abc123")
			: respond(command));
	}
}
