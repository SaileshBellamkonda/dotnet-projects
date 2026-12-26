// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>A history did not replay against the current code of a workflow.</summary>
public sealed class WorkflowReplayException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="WorkflowReplayException"/> class.</summary>
	public WorkflowReplayException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowReplayException"/> class with a message.</summary>
	/// <param name="message">Why the history did not replay.</param>
	public WorkflowReplayException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowReplayException"/> class with a message and a cause.</summary>
	/// <param name="message">Why the history did not replay.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public WorkflowReplayException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
