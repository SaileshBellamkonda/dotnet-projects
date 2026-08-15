// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Exceptions;

/// <summary>
/// The base of every failure a workflow store reports.
/// </summary>
/// <remarks>
/// Providers translate their own driver exceptions into this family so callers above the SPI never have to catch
/// a database-specific type. The distinction that matters to a caller is retryability, which is carried by the
/// subclass rather than by inspecting a code: see <see cref="TransientWorkflowStoreException"/>.
/// </remarks>
public class WorkflowStoreException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="WorkflowStoreException"/> class.</summary>
	public WorkflowStoreException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowStoreException"/> class with a message.</summary>
	/// <param name="message">The message describing the failure.</param>
	public WorkflowStoreException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowStoreException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public WorkflowStoreException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowStoreException"/> class with a message and a provider error code.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	public WorkflowStoreException(string? message, string? providerErrorCode)
		: base(message)
	{
		ProviderErrorCode = providerErrorCode;
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowStoreException"/> class with a message, a provider error code and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="providerErrorCode">The provider's own error code, preserved for diagnosis.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public WorkflowStoreException(string? message, string? providerErrorCode, Exception? innerException)
		: base(message, innerException)
	{
		ProviderErrorCode = providerErrorCode;
	}

	/// <summary>Gets the provider's own error code, or <see langword="null"/> if it did not supply one.</summary>
	/// <remarks>
	/// Kept for diagnosis only. Callers must branch on the exception type rather than on this string, which is
	/// provider-specific by definition and carries no meaning across implementations.
	/// </remarks>
	public string? ProviderErrorCode { get; }
}
