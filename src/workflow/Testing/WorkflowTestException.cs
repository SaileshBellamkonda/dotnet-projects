// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>A test environment could not do what a test asked: a wait could not finish, or a workflow did not complete.</summary>
/// <remarks>
/// The message about a wait that could not finish holds names, ids and states, never inputs, event data or results. The
/// message about a workflow that did not complete adds the failure the workflow ended with.
/// </remarks>
public sealed class WorkflowTestException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="WorkflowTestException"/> class.</summary>
	public WorkflowTestException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowTestException"/> class with a message.</summary>
	/// <param name="message">What could not be done.</param>
	public WorkflowTestException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowTestException"/> class with a message and a cause.</summary>
	/// <param name="message">What could not be done.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public WorkflowTestException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
