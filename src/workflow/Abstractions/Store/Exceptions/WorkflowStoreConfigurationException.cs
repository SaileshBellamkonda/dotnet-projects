// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Exceptions;

/// <summary>
/// A store was configured with settings it cannot operate under.
/// </summary>
/// <remarks>
/// Raised at startup rather than on first use wherever a provider can detect it, so a misconfiguration fails
/// the deployment instead of surfacing later as unexplained work-item failures.
/// </remarks>
public class WorkflowStoreConfigurationException : WorkflowStoreException
{
	/// <summary>Initializes a new instance of the <see cref="WorkflowStoreConfigurationException"/> class.</summary>
	public WorkflowStoreConfigurationException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowStoreConfigurationException"/> class with a message.</summary>
	/// <param name="message">The message describing the failure.</param>
	public WorkflowStoreConfigurationException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowStoreConfigurationException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public WorkflowStoreConfigurationException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowStoreConfigurationException"/> class with a message and a provider error code.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	public WorkflowStoreConfigurationException(string? message, string? providerErrorCode)
		: base(message, providerErrorCode)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowStoreConfigurationException"/> class with a message, a provider error code and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public WorkflowStoreConfigurationException(string? message, string? providerErrorCode, Exception? innerException)
		: base(message, providerErrorCode, innerException)
	{
	}
}
