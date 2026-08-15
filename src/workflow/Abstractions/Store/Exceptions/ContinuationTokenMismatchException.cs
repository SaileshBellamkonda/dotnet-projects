// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Exceptions;

/// <summary>
/// A query presented a continuation token that was issued for a different sort order.
/// </summary>
/// <remarks>
/// A token marks a position in one ordering. Read against the opposite one, it would silently serve rows the caller has
/// already seen and never serve others, so the store rejects the pair. This is the caller's input error, not a store
/// failure: repeat the order that produced the token, or start again without one.
/// </remarks>
public class ContinuationTokenMismatchException : WorkflowStoreException
{
	/// <summary>Initializes a new instance of the <see cref="ContinuationTokenMismatchException"/> class.</summary>
	public ContinuationTokenMismatchException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ContinuationTokenMismatchException"/> class with a message.</summary>
	/// <param name="message">The message describing the failure.</param>
	public ContinuationTokenMismatchException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ContinuationTokenMismatchException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public ContinuationTokenMismatchException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ContinuationTokenMismatchException"/> class with a message and a provider error code.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	public ContinuationTokenMismatchException(string? message, string? providerErrorCode)
		: base(message, providerErrorCode)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ContinuationTokenMismatchException"/> class with a message, a provider error code and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public ContinuationTokenMismatchException(string? message, string? providerErrorCode, Exception? innerException)
		: base(message, providerErrorCode, innerException)
	{
	}
}
