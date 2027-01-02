// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Exceptions;

/// <summary>
/// A connector version could not be published because the task hub already holds that name and version.
/// </summary>
public class WorkflowConnectorAlreadyExistsException : WorkflowStoreException
{
	/// <summary>Initializes a new instance of the <see cref="WorkflowConnectorAlreadyExistsException"/> class.</summary>
	public WorkflowConnectorAlreadyExistsException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowConnectorAlreadyExistsException"/> class with a message.</summary>
	/// <param name="message">The message describing the failure.</param>
	public WorkflowConnectorAlreadyExistsException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowConnectorAlreadyExistsException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public WorkflowConnectorAlreadyExistsException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowConnectorAlreadyExistsException"/> class with a message and a provider error code.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	public WorkflowConnectorAlreadyExistsException(string? message, string? providerErrorCode)
		: base(message, providerErrorCode)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowConnectorAlreadyExistsException"/> class with a message, a provider error code and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public WorkflowConnectorAlreadyExistsException(string? message, string? providerErrorCode, Exception? innerException)
		: base(message, providerErrorCode, innerException)
	{
	}
}
