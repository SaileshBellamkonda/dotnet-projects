// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>Why an execution failed, as this API reports it.</summary>
/// <remarks>
/// Mapped rather than reusing <see cref="FailureDetails"/>, which leaves <see cref="Category"/> off the wire when it
/// is <see cref="FailureCategory.Unknown"/> so that stored history keeps its shape.
/// </remarks>
internal sealed record WorkflowFailureResponse
{
	/// <summary>Gets the failing exception's fully-qualified type name.</summary>
	public required string ErrorType { get; init; }

	/// <summary>Gets the failing exception's message.</summary>
	public required string ErrorMessage { get; init; }

	/// <summary>Gets the failing exception's stack trace, when one was captured.</summary>
	public string? StackTrace { get; init; }

	/// <summary>Gets the failure of the failing exception's inner exception, when there was one.</summary>
	public WorkflowFailureResponse? InnerFailure { get; init; }

	/// <summary>Gets a value indicating whether this failure was marked as not to be retried.</summary>
	public required bool IsNonRetriable { get; init; }

	/// <summary>Gets the classification of why this failure happened.</summary>
	public required FailureCategory Category { get; init; }

	/// <summary>Gets additional diagnostic properties, when the failure carries any.</summary>
	public IReadOnlyDictionary<string, string>? Properties { get; init; }

	/// <summary>Maps an engine failure, with its whole inner chain, onto this API's shape.</summary>
	/// <param name="failure">The failure to map, or <see langword="null"/>.</param>
	/// <returns>The mapped response, or <see langword="null"/> when there is no failure.</returns>
	public static WorkflowFailureResponse? From(FailureDetails? failure)
		=> failure is null
			? null
			: new WorkflowFailureResponse
			{
				ErrorType = failure.ErrorType,
				ErrorMessage = failure.ErrorMessage,
				StackTrace = failure.StackTrace,
				InnerFailure = From(failure.InnerFailure),
				IsNonRetriable = failure.IsNonRetriable,
				Category = failure.Category,
				Properties = failure.Properties,
			};
}
