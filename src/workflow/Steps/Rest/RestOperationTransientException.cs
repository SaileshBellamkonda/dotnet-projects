// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Rest;

/// <summary>The exception of an operation that failed for now: a retry policy may repeat the call.</summary>
/// <remarks>The message names the connector, the operation and the status, and at most 500 characters that the operation's <c>errors</c> mapping selects from the response body, without the secrets of the connection.</remarks>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The standard three are here; the other constructors of the base carry details the step does not have.")]
public sealed class RestOperationTransientException : HttpRequestException
{
	/// <summary>Initializes a new instance of the <see cref="RestOperationTransientException"/> class.</summary>
	public RestOperationTransientException()
		: base("The REST operation failed.")
	{
	}

	/// <summary>Initializes a new instance of the <see cref="RestOperationTransientException"/> class with a message.</summary>
	/// <param name="message">The message that describes the failure.</param>
	public RestOperationTransientException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="RestOperationTransientException"/> class with a message and a cause.</summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public RestOperationTransientException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	internal RestOperationTransientException(string message, string connector, string operation, int? status)
		: base(message, inner: null, statusCode: (System.Net.HttpStatusCode?)status)
	{
		Connector = connector;
		Operation = operation;
		Status = status;
	}

	/// <summary>Gets the connector.</summary>
	/// <value>Its name, or <see langword="null"/>.</value>
	public string? Connector { get; }

	/// <summary>Gets the operation.</summary>
	/// <value>Its name, or <see langword="null"/>.</value>
	public string? Operation { get; }

	/// <summary>Gets the status of the response.</summary>
	/// <value>The status, or <see langword="null"/> when no response was read.</value>
	public int? Status { get; }
}
