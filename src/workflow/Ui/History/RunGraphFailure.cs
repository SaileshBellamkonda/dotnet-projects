// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>What a history record says about a failure. Every part is optional, because records differ in what they carry.</summary>
public sealed record RunGraphFailure
{
	/// <summary>Gets the type name of the error.</summary>
	public string? ErrorType { get; init; }

	/// <summary>Gets the error message.</summary>
	public string? ErrorMessage { get; init; }

	/// <summary>Gets the stack trace.</summary>
	public string? StackTrace { get; init; }

	/// <summary>Gets the reason the record states.</summary>
	public string? Reason { get; init; }

	/// <summary>Gets the free-form details the record states.</summary>
	public string? Details { get; init; }

	/// <summary>Gets the failure that caused this one.</summary>
	public RunGraphFailure? InnerFailure { get; init; }
}
