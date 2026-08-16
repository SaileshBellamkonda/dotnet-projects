// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Http;

/// <summary>
/// Represents an HTTP request model for JSON-based API calls within workflows.
/// </summary>
/// <param name="Path">
/// The path of the request, relative to the base address of the HTTP client, which it is appended to. It is sent as a path only (a
/// <c>?</c> or <c>#</c> in it is escaped; use <paramref name="Query"/> for query parameters). One leading <c>/</c> is optional:
/// <c>/v1/orders</c> and <c>v1/orders</c> request the same address. A path with a scheme, a leading <c>//</c> or a <c>..</c>
/// segment fails the step.
/// </param>
/// <param name="PathExpression">Optional JMESPath expression to extract specific data from the response.</param>
/// <param name="Body">Optional JSON body for POST, PUT, or PATCH operations.</param>
/// <param name="Query">Optional query string parameters.</param>
/// <param name="Headers">Optional HTTP headers.</param>
/// <remarks>
/// Supports dynamic path/query construction and JMESPath-based response extraction. Use HTTPS and proper authentication for sensitive operations.
/// </remarks>
/// <seealso cref="JsonHttpRequestOptions"/>
/// <seealso cref="JsonNode"/>
public record JsonHttpRequestV1(
	string Path,
	string? PathExpression = null,
	JsonNode? Body = null,
	Dictionary<string, string>? Query = null,
	Dictionary<string, string>? Headers = null
	) : BaseInput
{
	/// <summary>
	/// Gets or sets additional options for controlling the HTTP request behavior.
	/// </summary>
	/// <value>A <see cref="JsonHttpRequestOptions"/> enumeration value specifying the desired request options.</value>
	public JsonHttpRequestOptions Options { get; init; } = JsonHttpRequestOptions.None;

	/// <summary>
	/// Gets or sets how long this specific request may run before it is canceled, or <see langword="null"/> to rely solely on the caller's own <see cref="CancellationToken"/>.
	/// </summary>
	/// <value>A <see cref="TimeSpan"/> bounding this request, or <see langword="null"/>.</value>
	/// <remarks>Combined with the calling <see cref="CancellationToken"/> rather than replacing it, so either one canceling ends the request.</remarks>
	public TimeSpan? Timeout { get; init; }
}
