// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Exceptions;

/// <summary>
/// A workflow could not be started because an instance with that id already exists in a status the request declared a duplicate.
/// </summary>
/// <remarks>
/// Raised only when <see cref="CreateWorkflowRequest.DedupeStatuses"/> matched. This is the expected outcome
/// of an idempotent start, not necessarily a fault: a caller retrying a create it already made should treat it
/// as success.
/// </remarks>
public class WorkflowInstanceAlreadyExistsException : WorkflowStoreException
{
	/// <summary>Initializes a new instance of the <see cref="WorkflowInstanceAlreadyExistsException"/> class.</summary>
	public WorkflowInstanceAlreadyExistsException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowInstanceAlreadyExistsException"/> class with a message.</summary>
	/// <param name="message">The message describing the failure.</param>
	public WorkflowInstanceAlreadyExistsException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowInstanceAlreadyExistsException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public WorkflowInstanceAlreadyExistsException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowInstanceAlreadyExistsException"/> class with a message and a provider error code.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	public WorkflowInstanceAlreadyExistsException(string? message, string? providerErrorCode)
		: base(message, providerErrorCode)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowInstanceAlreadyExistsException"/> class with a message, a provider error code and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public WorkflowInstanceAlreadyExistsException(string? message, string? providerErrorCode, Exception? innerException)
		: base(message, providerErrorCode, innerException)
	{
	}
}
