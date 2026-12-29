// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Exceptions;

/// <summary>
/// A schedule could not be updated because it is at another revision than the caller read.
/// </summary>
/// <remarks>Nothing is changed. A caller reads the schedule again and decides whether its change still applies.</remarks>
public class WorkflowScheduleRevisionConflictException : WorkflowStoreException
{
	/// <summary>Initializes a new instance of the <see cref="WorkflowScheduleRevisionConflictException"/> class.</summary>
	public WorkflowScheduleRevisionConflictException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowScheduleRevisionConflictException"/> class with a message.</summary>
	/// <param name="message">The message describing the failure.</param>
	public WorkflowScheduleRevisionConflictException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowScheduleRevisionConflictException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public WorkflowScheduleRevisionConflictException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowScheduleRevisionConflictException"/> class with a message and a provider error code.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	public WorkflowScheduleRevisionConflictException(string? message, string? providerErrorCode)
		: base(message, providerErrorCode)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowScheduleRevisionConflictException"/> class with a message, a provider error code and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public WorkflowScheduleRevisionConflictException(string? message, string? providerErrorCode, Exception? innerException)
		: base(message, providerErrorCode, innerException)
	{
	}
}
