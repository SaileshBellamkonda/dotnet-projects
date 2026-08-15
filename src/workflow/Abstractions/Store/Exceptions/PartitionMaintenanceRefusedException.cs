// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Exceptions;

/// <summary>
/// A maintenance round was not allowed to remove an expired partition: the role it ran the statement as lacks the right.
/// </summary>
/// <remarks>
/// Raised by <see cref="IWorkflowStoreMaintenance.RunMaintenanceAsync"/> after the rest of the round, and by nothing else,
/// so that a caller can say what to change without reading the provider's own text. A later round fails the same way until
/// the role is changed.
/// </remarks>
public class PartitionMaintenanceRefusedException : WorkflowStoreConfigurationException
{
	/// <summary>Initializes a new instance of the <see cref="PartitionMaintenanceRefusedException"/> class.</summary>
	public PartitionMaintenanceRefusedException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="PartitionMaintenanceRefusedException"/> class with a message.</summary>
	/// <param name="message">The message describing the failure.</param>
	public PartitionMaintenanceRefusedException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="PartitionMaintenanceRefusedException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public PartitionMaintenanceRefusedException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="PartitionMaintenanceRefusedException"/> class with a message and a provider error code.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	public PartitionMaintenanceRefusedException(string? message, string? providerErrorCode)
		: base(message, providerErrorCode)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="PartitionMaintenanceRefusedException"/> class with a message, a provider error code and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public PartitionMaintenanceRefusedException(string? message, string? providerErrorCode, Exception? innerException)
		: base(message, providerErrorCode, innerException)
	{
	}
}
