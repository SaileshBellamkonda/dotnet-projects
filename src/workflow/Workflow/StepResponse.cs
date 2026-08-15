// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Represents the response from a step execution with status code, error message, and optional metadata.
/// </summary>
/// <remarks>
/// <para>
/// This record provides a consistent response format for all steps in the solution. It includes a required status code
/// that indicates the execution outcome, an optional error message for failure scenarios, and extensible additional data for metadata.
/// </para>
/// <para>
/// Use this class for steps that need to return execution status without a typed data payload. For steps that return
/// data, use <see cref="StepResponse{T}"/> instead.
/// </para>
/// </remarks>
/// <seealso cref="StepResponse{T}"/>
/// <seealso cref="StepCode"/>
public record StepResponse
{
	/// <summary>
	/// Gets the step execution status code indicating the outcome of the operation.
	/// </summary>
	/// <value>
	/// An <see cref="StepCode"/> enum value indicating the execution outcome such as Success, Failure, NotFound, or other status codes.
	/// </value>
	/// <remarks>
	/// This property is required and must be set during object initialization. It provides a standardized way to communicate
	/// execution results across all steps in the solution. The requirement is also enforced when deserializing:
	/// <see cref="System.Text.Json"/> honors <see langword="required"/> and rejects a payload that omits <c>code</c>
	/// rather than defaulting it to a value <see cref="StepCode"/> declares no member for.
	/// </remarks>
	public required StepCode Code { get; init; }

	/// <summary>
	/// Gets the error message describing why the step failed, if applicable.
	/// </summary>
	/// <value>
	/// A string containing the error message describing the failure reason, or <see langword="null"/> if the step succeeded or no error details are available.
	/// </value>
	/// <remarks>
	/// This property should be populated when <see cref="Code"/> indicates a failure status. It provides human-readable
	/// error information that can be used for logging, diagnostics, or error reporting.
	/// </remarks>
	public string? Error { get; init; }

	/// <summary>
	/// Gets additional metadata or contextual information about the step execution.
	/// </summary>
	/// <value>
	/// A <see cref="Dictionary{TKey, TValue}"/> containing key-value pairs of additional metadata. Defaults to an empty dictionary, never <see langword="null"/>.
	/// </value>
	/// <remarks>
	/// <para>
	/// Use this property for supplementary information such as timing metrics, resource identifiers, configuration details,
	/// diagnostic data, or business-specific metadata that doesn't fit into the standard response structure.
	/// </para>
	/// <para>
	/// Common use cases include execution duration, retry counts, correlation identifiers, or feature flags that influenced
	/// the step execution.
	/// </para>
	/// </remarks>
	public Dictionary<string, object> AdditionalData { get; init; } = [];
}

/// <summary>
/// Represents a typed response from a step execution with a strongly-typed data payload.
/// </summary>
/// <typeparam name="T">The type of data returned by the step. Must be a non-null reference type.</typeparam>
/// <remarks>
/// <para>
/// This generic record extends <see cref="StepResponse"/> by adding a strongly-typed <see cref="Data"/> property that
/// contains the step's result payload. It provides type-safe access to step results while maintaining the standard
/// status code and error message structure.
/// </para>
/// <para>
/// The <see cref="Data"/> property is typically <see langword="null"/> when <see cref="StepResponse.Code"/> indicates
/// a failure status, and contains the actual result data when the step succeeds.
/// </para>
/// </remarks>
/// <seealso cref="StepResponse"/>
/// <seealso cref="StepCode"/>
public record StepResponse<T> : StepResponse where T : notnull
{
	/// <summary>
	/// Gets the strongly-typed data payload returned by the step execution.
	/// </summary>
	/// <value>
	/// An instance of type <typeparamref name="T"/> containing the operation result data, or <see langword="null"/> if the step failed
	/// or did not produce a result.
	/// </value>
	/// <remarks>
	/// This property provides type-safe access to the step result. Check the <see cref="StepResponse.Code"/> property
	/// before accessing this property to ensure the step succeeded. Attempting to use <see cref="Data"/> when the step
	/// failed may result in null reference issues.
	/// </remarks>
	public T? Data { get; init; }
}
