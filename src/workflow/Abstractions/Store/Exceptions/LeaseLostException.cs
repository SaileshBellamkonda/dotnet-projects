// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Exceptions;

/// <summary>
/// A lease expired or was reassigned before the work it protected finished.
/// </summary>
/// <remarks>
/// Not an error in the system so much as a race the design anticipates: another worker has taken the work, so
/// this one must abandon what it was doing without recording anything. Retrying the same operation is wrong —
/// the correct response is to drop the work item and fetch again.
/// <para>
/// Raised by renewal, by the two atomic completion operations and by acknowledging an approval notice. Deliberately
/// <strong>never</strong> raised by the abandon and release operations: giving up a lease one no longer holds is
/// already the intended outcome.
/// </para>
/// </remarks>
public class LeaseLostException : WorkflowStoreException
{
	/// <summary>Initializes a new instance of the <see cref="LeaseLostException"/> class.</summary>
	public LeaseLostException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="LeaseLostException"/> class with a message.</summary>
	/// <param name="message">The message describing the failure.</param>
	public LeaseLostException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="LeaseLostException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public LeaseLostException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="LeaseLostException"/> class with a message and a provider error code.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	public LeaseLostException(string? message, string? providerErrorCode)
		: base(message, providerErrorCode)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="LeaseLostException"/> class with a message, a provider error code and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public LeaseLostException(string? message, string? providerErrorCode, Exception? innerException)
		: base(message, providerErrorCode, innerException)
	{
	}
}
