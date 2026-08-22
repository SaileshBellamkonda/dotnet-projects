// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Represents the response from a Durable Task Framework activity execution with status code, error message, and optional metadata.
/// </summary>
/// <remarks>
/// <para>
/// This record provides a consistent response format for all DTFx activities in the solution. It includes a required status code
/// that indicates the execution outcome, an optional error message for failure scenarios, and extensible additional data for metadata.
/// </para>
/// <para>
/// Use this class for activities that need to return execution status without a typed data payload. For activities that return
/// data, use <see cref="ActivityResponse{T}"/> instead.
/// </para>
/// </remarks>
/// <seealso cref="ActivityResponse{T}"/>
/// <seealso cref="ActivityCode"/>
public record ActivityResponse
{
	/// <summary>
	/// Gets the activity execution status code indicating the outcome of the operation.
	/// </summary>
	/// <value>
	/// An <see cref="ActivityCode"/> enum value indicating the execution outcome such as Success, Failure, NotFound, or other status codes.
	/// </value>
	/// <remarks>
	/// This property is required and must be set during object initialization. It provides a standardized way to communicate
	/// execution results across all activities in the solution.
	/// </remarks>
	[JsonProperty("code", Required = Required.Always)]
	public required ActivityCode Code { get; init; }

	/// <summary>
	/// Gets the error message describing why the activity failed, if applicable.
	/// </summary>
	/// <value>
	/// A string containing the error message describing the failure reason, or <see langword="null"/> if the activity succeeded or no error details are available.
	/// </value>
	/// <remarks>
	/// This property should be populated when <see cref="Code"/> indicates a failure status. It provides human-readable
	/// error information that can be used for logging, diagnostics, or error reporting.
	/// </remarks>
	public string? Error { get; init; }

	/// <summary>
	/// Gets additional metadata or contextual information about the activity execution.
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
	/// the activity execution.
	/// </para>
	/// </remarks>
	public Dictionary<string, object> AdditionalData { get; init; } = [];
}

/// <summary>
/// Represents a typed response from a Durable Task Framework activity execution with a strongly-typed data payload.
/// </summary>
/// <typeparam name="T">The type of data returned by the activity. Must be a non-null reference type.</typeparam>
/// <remarks>
/// <para>
/// This generic record extends <see cref="ActivityResponse"/> by adding a strongly-typed <see cref="Data"/> property that
/// contains the activity's result payload. It provides type-safe access to activity results while maintaining the standard
/// status code and error message structure.
/// </para>
/// <para>
/// The <see cref="Data"/> property is typically <see langword="null"/> when <see cref="ActivityResponse.Code"/> indicates
/// a failure status, and contains the actual result data when the activity succeeds.
/// </para>
/// </remarks>
/// <seealso cref="ActivityResponse"/>
/// <seealso cref="ActivityCode"/>
public record ActivityResponse<T> : ActivityResponse where T : notnull
{
	/// <summary>
	/// Gets the strongly-typed data payload returned by the activity execution.
	/// </summary>
	/// <value>
	/// An instance of type <typeparamref name="T"/> containing the operation result data, or <see langword="null"/> if the activity failed
	/// or did not produce a result.
	/// </value>
	/// <remarks>
	/// This property provides type-safe access to the activity result. Check the <see cref="ActivityResponse.Code"/> property
	/// before accessing this property to ensure the activity succeeded. Attempting to use <see cref="Data"/> when the activity
	/// failed may result in null reference issues.
	/// </remarks>
	public T? Data { get; init; }
}
