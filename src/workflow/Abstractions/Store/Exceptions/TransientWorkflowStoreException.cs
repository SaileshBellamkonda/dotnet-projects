// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Exceptions;

/// <summary>
/// A store failure that may succeed if retried — a timeout, a dropped connection, a deadlock victim.
/// </summary>
/// <remarks>
/// This is the retryability signal for the whole family. A caller may retry this and must not retry a plain
/// <see cref="WorkflowStoreException"/>, which reports a failure that will recur identically.
/// </remarks>
public class TransientWorkflowStoreException : WorkflowStoreException
{
	/// <summary>Initializes a new instance of the <see cref="TransientWorkflowStoreException"/> class.</summary>
	public TransientWorkflowStoreException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="TransientWorkflowStoreException"/> class with a message.</summary>
	/// <param name="message">The message describing the failure.</param>
	public TransientWorkflowStoreException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="TransientWorkflowStoreException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public TransientWorkflowStoreException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="TransientWorkflowStoreException"/> class with a message and a provider error code.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	public TransientWorkflowStoreException(string? message, string? providerErrorCode)
		: base(message, providerErrorCode)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="TransientWorkflowStoreException"/> class with a message, a provider error code and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public TransientWorkflowStoreException(string? message, string? providerErrorCode, Exception? innerException)
		: base(message, providerErrorCode, innerException)
	{
	}
}
