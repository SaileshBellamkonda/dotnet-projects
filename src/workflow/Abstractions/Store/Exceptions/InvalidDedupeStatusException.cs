// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Exceptions;

/// <summary>
/// A workflow could not be started because <see cref="CreateWorkflowRequest.DedupeStatuses"/> named a status that is not terminal.
/// </summary>
/// <remarks>
/// Replacing a Running, Pending, or Suspended instance would destroy history a live claim may still be
/// replaying from, so the store rejects the request outright rather than performing the replace.
/// </remarks>
public class InvalidDedupeStatusException : WorkflowStoreException
{
	/// <summary>Initializes a new instance of the <see cref="InvalidDedupeStatusException"/> class.</summary>
	public InvalidDedupeStatusException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="InvalidDedupeStatusException"/> class with a message.</summary>
	/// <param name="message">The message describing the failure.</param>
	public InvalidDedupeStatusException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="InvalidDedupeStatusException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public InvalidDedupeStatusException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="InvalidDedupeStatusException"/> class with a message and a provider error code.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	public InvalidDedupeStatusException(string? message, string? providerErrorCode)
		: base(message, providerErrorCode)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="InvalidDedupeStatusException"/> class with a message, a provider error code and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public InvalidDedupeStatusException(string? message, string? providerErrorCode, Exception? innerException)
		: base(message, providerErrorCode, innerException)
	{
	}
}
