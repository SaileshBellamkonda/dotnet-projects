// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Exceptions;

/// <summary>
/// Thrown when a replayed history event does not match the action the current workflow code produced at the
/// same sequence position — evidence that the workflow's code changed after the instance had already started
/// running.
/// </summary>
/// <remarks>
/// Never escapes
/// <see cref="WorkflowReplayExecutor.Execute"/>: the executor catches it and folds it into a
/// <see cref="Command.CompleteWorkflowAction"/> with <see cref="WorkflowStatus.Failed"/>, so the dispatcher
/// always sees a normal completion action to checkpoint, never a propagating exception.
/// </remarks>
public sealed class NonDeterministicWorkflowException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="NonDeterministicWorkflowException"/> class.</summary>
	public NonDeterministicWorkflowException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="NonDeterministicWorkflowException"/> class.</summary>
	/// <param name="message">The message that describes the error.</param>
	public NonDeterministicWorkflowException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="NonDeterministicWorkflowException"/> class.</summary>
	/// <param name="message">The message that describes the error.</param>
	/// <param name="innerException">The exception that is the cause of the current exception.</param>
	public NonDeterministicWorkflowException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
