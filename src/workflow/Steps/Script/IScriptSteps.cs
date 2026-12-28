// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Script;

/// <summary>Workflow steps that run the configured programs of a worker.</summary>
public interface IScriptSteps
{
	/// <summary>Runs a configured command and waits for it to end.</summary>
	/// <remarks>
	/// No shell is used, and no program or script text comes from the request. A step that runs again starts the program again.
	/// A failure never repeats an argument, a variable, the standard input or an output of the program.
	/// </remarks>
	/// <param name="request">Which command to run, and with what.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step and ends the program.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code and the output.</returns>
	/// <exception cref="StepFailureException">The command is not configured, an argument, standard input, variable, working folder or time is refused, the program cannot be started, runs too long or cannot be ended, or its exit code is not a success.</exception>
	[Step(Name = "Script/Run", Version = "V1", Label = "Run a program",
		Description = "Runs a configured program without a shell.", ConnectionsMarked = true)]
	Task<ScriptRunResultV1> RunV1Async(ScriptRunRequestV1 request, CancellationToken cancellationToken = default);
}
