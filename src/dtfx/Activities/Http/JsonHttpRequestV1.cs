// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Represents an HTTP request model for JSON-based API calls within DTFx orchestrations.
/// </summary>
/// <param name="Path">
/// The path of the request, relative to the base address of the HTTP client, which it is appended to. A leading <c>/</c> is
/// optional: <c>/v1/orders</c> and <c>v1/orders</c> request the same address. No path leaves the host of the base address, and
/// a path with a <c>.</c> or <c>..</c> segment fails the activity without sending a request.
/// </param>
/// <param name="PathExpression">Optional JMESPath expression to extract specific data from the response.</param>
/// <param name="Body">Optional JSON body for POST, PUT, or PATCH operations.</param>
/// <param name="Query">Optional query string parameters.</param>
/// <param name="Headers">Optional HTTP headers.</param>
/// <remarks>
/// Supports dynamic path/query construction and JMESPath-based response extraction. Use HTTPS and proper authentication for sensitive operations.
/// </remarks>
/// <seealso cref="JsonHttpRequestOptions"/>
/// <seealso href="https://github.com/Azure/durabletask">Durable Task Framework documentation</seealso>
public record JsonHttpRequestV1(
	string Path,
	string? PathExpression = null,
	JToken? Body = null,
	Dictionary<string, string>? Query = null,
	Dictionary<string, string>? Headers = null
	) : BaseInput
{
	/// <summary>
	/// Gets or sets additional options for controlling the HTTP request behavior.
	/// </summary>
	/// <value>A <see cref="JsonHttpRequestOptions"/> enumeration value specifying the desired request options.</value>
	public JsonHttpRequestOptions Options { get; init; } = JsonHttpRequestOptions.None;
}
