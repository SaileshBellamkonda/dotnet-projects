// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Exceptions;

/// <summary>
/// Thrown to a caller that asks for an execution to be run again from a task it cannot be run again from.
/// </summary>
public sealed class WorkflowRerunRefusedException : InvalidOperationException
{
	/// <summary>Initializes a new instance of the <see cref="WorkflowRerunRefusedException"/> class.</summary>
	/// <param name="refusal">Why the request is refused.</param>
	/// <param name="message">The refusal in words.</param>
	public WorkflowRerunRefusedException(WorkflowRerunRefusal refusal, string message)
		: base(message)
		=> Refusal = refusal;

	/// <summary>Initializes a new instance of the <see cref="WorkflowRerunRefusedException"/> class.</summary>
	public WorkflowRerunRefusedException()
		: base("The execution cannot be run again from that task.")
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowRerunRefusedException"/> class.</summary>
	/// <param name="message">The exception message.</param>
	public WorkflowRerunRefusedException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowRerunRefusedException"/> class.</summary>
	/// <param name="message">The exception message.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public WorkflowRerunRefusedException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets why the request is refused, or <see langword="null"/> if this instance was not given a reason.</summary>
	public WorkflowRerunRefusal? Refusal { get; }
}
