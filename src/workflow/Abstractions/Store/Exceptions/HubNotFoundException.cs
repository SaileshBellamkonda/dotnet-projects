// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Exceptions;

/// <summary>
/// The task hub, or the schema behind it, does not exist.
/// </summary>
/// <remarks>
/// Usually a deployment ordering problem rather than a runtime fault — the worker started before the schema was
/// created. A store also throws it for a write that loses to a deletion of its hub, which then stores nothing.
/// Distinguished from a generic failure so a host can report the actionable cause instead of a connection error.
/// </remarks>
public class HubNotFoundException : WorkflowStoreException
{
	/// <summary>Initializes a new instance of the <see cref="HubNotFoundException"/> class.</summary>
	public HubNotFoundException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="HubNotFoundException"/> class with a message.</summary>
	/// <param name="message">The message describing the failure.</param>
	public HubNotFoundException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="HubNotFoundException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public HubNotFoundException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="HubNotFoundException"/> class with a message and a provider error code.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	public HubNotFoundException(string? message, string? providerErrorCode)
		: base(message, providerErrorCode)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="HubNotFoundException"/> class with a message, a provider error code and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public HubNotFoundException(string? message, string? providerErrorCode, Exception? innerException)
		: base(message, providerErrorCode, innerException)
	{
	}
}
