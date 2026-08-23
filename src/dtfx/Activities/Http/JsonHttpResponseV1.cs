// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Represents an HTTP response model for JSON-based APIs.
/// </summary>
/// <param name="StatusCode">The <see cref="HttpStatusCode"/> returned by the HTTP operation.</param>
/// <param name="Content">The parsed JSON content as a <see cref="JToken"/>. May be <see langword="null"/> if parsing fails.</param>
/// <param name="Headers">HTTP response headers. May be <see langword="null"/> if unavailable.</param>
/// <param name="RawContent">The raw response body for diagnostics. May be <see langword="null"/> if not captured.</param>
/// <remarks>
/// <para>
/// <b>Purpose and Usage:</b>
/// <list type="bullet">
///   <item>Provides a unified structure for handling HTTP responses in Durable Task Framework (DTFx) orchestrations and activities.</item>
///   <item>Supports both successful and error responses, including non-JSON payloads.</item>
///   <item>Facilitates advanced diagnostics by exposing both parsed and raw content.</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration Notes:</b>
/// <list type="bullet">
///   <item>Intended for use in DTFx HTTP activity patterns, but can be reused in other HTTP client scenarios.</item>
///   <item>Versioned for forward compatibility; breaking changes require a new versioned record.</item>
///   <item>Supports extensibility for additional metadata or error details in future versions.</item>
/// </list>
/// </para>
/// <para>
/// <b>Security Considerations:</b>
/// <list type="bullet">
///   <item>Raw content may contain sensitive data; handle with care in logs or error messages.</item>
///   <item>Headers may expose authentication or correlation information; restrict access as needed.</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Example usage in a DTFx activity
/// var response = await httpClient.SendAsync(request, cancellationToken);
/// var jsonResponse = new JsonHttpResponseV1(
///     response.StatusCode,
///     JToken.Parse(await response.Content.ReadAsStringAsync()),
///     response.Headers.ToDictionary(h =&gt; h.Key, h =&gt; h.Value),
///     await response.Content.ReadAsStringAsync()
/// );
/// if (jsonResponse.IsSuccessCode())
/// {
///     // Process jsonResponse.Content
/// }
/// else
/// {
///     // Handle error using jsonResponse.RawContent
/// }
/// </code>
/// </example>
/// <seealso href="https://docs.microsoft.com/en-us/dotnet/api/system.net.http.httpresponsemessage">HttpResponseMessage Documentation</seealso>
/// <seealso cref="BaseResult"/>
public record JsonHttpResponseV1(
	HttpStatusCode StatusCode,
	JToken? Content = null,
	Dictionary<string, IEnumerable<string>>? Headers = null,
	string? RawContent = null
	) : BaseResult
{
	/// <summary>
	/// Determines if the HTTP response indicates a successful operation based on status code.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> if the status code is in the 2xx success range; otherwise, <see langword="false"/>.
	/// </returns>
	public bool IsSuccessCode() => (int)StatusCode is >= 200 and <= 299;
}
