// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

namespace GoldBull.ServiceNow.Api.Client.Internal;

/// <summary>
/// Unwraps ServiceNow's <c>{"result": ...}</c> envelope for the generic Table and Attachment client methods, so Refit deserializes the record, the list or the attachment itself.
/// </summary>
/// <remarks>
/// <para>
/// ServiceNow answers every Table and Attachment API call with an object whose <c>result</c> property holds the payload. The generic client methods
/// (<c>GetAsync&lt;T&gt;</c>, <c>CreateAsync</c>, <c>UpdateAsync</c>, <c>ReplaceAsync</c>, <c>DeleteAsync</c>, <c>QueryAsync&lt;T&gt;</c>, the attachment uploads, and the helpers built on them such as
/// <see cref="ServiceNowTableApiClientExtensions.GetFieldsNamesAsync"/>) declare the payload type as their response type, so this handler replaces the response body with the value of <c>result</c>.
/// </para>
/// <para>
/// A response is unwrapped only when every condition holds:
/// </para>
/// <list type="bullet">
///   <item>The call comes from <see cref="IServiceNowTableApiClient"/>, <see cref="IServiceNowAttachmentApiClient"/> or the unified <see cref="IServiceNowApiClient"/>. Refit's generated clients identify the call through the
///   <c>Refit.InterfaceType</c> and <c>Refit.MethodName</c> request options, which every generated request carries.</item>
///   <item>The method is not one of the six legacy table methods (<see cref="IServiceNowTableApiClient.GetRecordsAsync"/>, <see cref="IServiceNowTableApiClient.CreateRecordAsync"/>,
///   <see cref="IServiceNowTableApiClient.GetRecordByIdAsync"/>, <see cref="IServiceNowTableApiClient.UpdateRecordAsync"/>, <see cref="IServiceNowTableApiClient.ReplaceRecordAsync"/> and
///   <see cref="IServiceNowTableApiClient.DeleteRecordAsync"/>). Their return types, <see cref="ServiceNowTableQueryResult"/> and <see cref="ServiceNowTableRecordResult"/>, model the envelope themselves, and they share URL templates with the
///   generic methods, so only the method name tells them apart.</item>
///   <item>The request path is a Table or Attachment API path (<c>/api/now/[version/]table/</c> or <c>/api/now/[version/]attachment/</c>). Import Set calls never match, so their <c>import_set</c> and <c>staging_table</c> members stay in place.</item>
///   <item>The response is a success other than 204 No Content, and its body is a UTF-8 JSON document (a <c>application/json</c> or <c>+json</c> media type, with no other charset) whose root is an object with a <c>result</c> property.</item>
/// </list>
/// <para>
/// Everything else passes through untouched: error responses (their <c>error</c> body is what Refit reports), 204 and empty bodies, other media types, invalid JSON, JSON arrays and objects without <c>result</c>.
/// The response content is replaced only when a <c>result</c> property was found; the replacement keeps the original content headers except <c>Content-Length</c>, which describes the new body.
/// </para>
/// <para>
/// The handler is added once per HTTP client name by the Table, Attachment and unified registrations. The Import Set registration does not add it.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection or DI in certain advanced scenarios, such as when dynamically composing HTTP handler pipelines for ServiceNow integration. It is not directly instantiated in user code, but is used as part of the HTTP request processing pipeline when registered. Suppression is required to avoid false positives from static analysis tools, as direct instantiation is not expected in user code.")]
internal sealed partial class ServiceNowTransformingHandler : DelegatingHandler
{
	/// <summary>
	/// The property of a ServiceNow response that holds the payload.
	/// </summary>
	private const string RESULT_PROPERTY = "result";

	/// <summary>
	/// The header whose value no longer describes the body once the envelope is removed.
	/// </summary>
	private const string CONTENT_LENGTH_HEADER = "Content-Length";

	/// <summary>
	/// The request option under which Refit's generated clients store the top-level interface type the method was called from.
	/// </summary>
	private static readonly HttpRequestOptionsKey<Type> _interfaceTypeKey = new(HttpRequestMessageOptions.InterfaceType);

	/// <summary>
	/// The request option under which Refit's generated clients store the name of the interface method.
	/// </summary>
	private static readonly HttpRequestOptionsKey<string> _methodNameKey = new(HttpRequestMessageOptions.MethodName);

	/// <summary>
	/// The client interfaces whose generic methods are unwrapped.
	/// </summary>
	private static readonly FrozenSet<Type> _unwrappedInterfaces = new[]
	{
		typeof(IServiceNowTableApiClient),
		typeof(IServiceNowAttachmentApiClient),
		typeof(IServiceNowApiClient)
	}.ToFrozenSet();

	/// <summary>
	/// The legacy table methods, whose return types model the envelope themselves and so must keep seeing it. Built with <see langword="nameof"/> so a rename breaks the build.
	/// </summary>
	private static readonly FrozenSet<string> _legacyMethodNames = new[]
	{
		nameof(IServiceNowTableApiClient.GetRecordsAsync),
		nameof(IServiceNowTableApiClient.CreateRecordAsync),
		nameof(IServiceNowTableApiClient.GetRecordByIdAsync),
		nameof(IServiceNowTableApiClient.UpdateRecordAsync),
		nameof(IServiceNowTableApiClient.ReplaceRecordAsync),
		nameof(IServiceNowTableApiClient.DeleteRecordAsync)
	}.ToFrozenSet(StringComparer.Ordinal);

	/// <summary>
	/// Regexes for matching ServiceNow API paths that require response transformation.
	/// Only responses from these paths will be processed to extract the "result" property.
	/// </summary>
	private static readonly IEnumerable<Regex> _serviceNowApiPathRegexes = [GetServiceNowTableApiPathRegex(), GetServiceNowAttachmentApiPathRegex()];

	/// <summary>
	/// Gets regex for matching ServiceNow table API paths.
	/// </summary>
	/// <returns>A <see cref="Regex"/> for matching table API paths.</returns>
	[GeneratedRegex("/api/now/(?:[^/]+/)?table/", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
	private static partial Regex GetServiceNowTableApiPathRegex();

	/// <summary>
	/// Gets regex for matching ServiceNow attachment API paths.
	/// </summary>
	/// <returns>A <see cref="Regex"/> for matching attachment API paths.</returns>
	[GeneratedRegex("/api/now/(?:[^/]+/)?attachment/", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
	private static partial Regex GetServiceNowAttachmentApiPathRegex();

	/// <summary>
	/// Sends an HTTP request synchronously after transformation.
	/// </summary>
	/// <param name="request">The HTTP request to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The HTTP response message.</returns>
	/// <remarks>
	/// Bridges to <see cref="SendAsync(HttpRequestMessage, CancellationToken)"/> by blocking. Refit only sends asynchronously, and reading the body needs the same code on both paths; a
	/// separate synchronous path would also require every inner handler to implement synchronous sends, which handlers that only implement <c>SendAsync</c> do not.
	/// </remarks>
	protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
		=> SendAsync(request, cancellationToken).GetAwaiter().GetResult();

	/// <summary>
	/// Sends an HTTP request asynchronously and transforms ServiceNow responses.
	/// </summary>
	/// <param name="request">The HTTP request to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{HttpResponseMessage}"/> representing the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="request"/> is <see langword="null"/>.</exception>
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		// Send the request using the base handler and get the response
		HttpResponseMessage response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

		// Only successful responses of generic Table and Attachment calls can carry an envelope to remove; leave everything else as it is
		if (!IsUnwrapCandidate(request, response))
		{
			return response;
		}

		try
		{
			// Read the body; ReadAsByteArrayAsync buffers the content, so the original stays readable when the body is left as it is
			byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			if (TryExtractResult(body, out byte[]? result))
			{
				ReplaceContent(response, result);
			}
		}
		catch
		{
			// The caller never sees the response, so release it before the failure (for example a cancelled read) propagates
			response.Dispose();
			throw;
		}

		return response;
	}

	/// <summary>
	/// Determines whether a response might carry an envelope that this handler removes.
	/// </summary>
	/// <param name="request">The request that produced <paramref name="response"/>.</param>
	/// <param name="response">The response to examine.</param>
	/// <returns><see langword="true"/> when the call, the path, the status and the media type all qualify; the body still has to hold a <c>result</c> property.</returns>
	private static bool IsUnwrapCandidate(HttpRequestMessage request, HttpResponseMessage response)
	{
		// Errors keep their body (Refit reports it), and 204 or an empty body has nothing to read
		if (!response.IsSuccessStatusCode
			|| response.StatusCode == HttpStatusCode.NoContent
			|| response.Content.Headers.ContentLength == 0)
		{
			return false;
		}

		// Only the generic methods of the Table and Attachment clients are unwrapped, never the legacy methods or the Import Set client
		if (!TryGetRefitMethod(request, out Type? interfaceType, out string? methodName)
			|| !_unwrappedInterfaces.Contains(interfaceType)
			|| _legacyMethodNames.Contains(methodName))
		{
			return false;
		}

		// Only requests that match the ServiceNow Table or Attachment API path
		string path = request.RequestUri?.AbsolutePath ?? string.Empty;
		return _serviceNowApiPathRegexes.Any(regex => regex.IsMatch(path)) && IsUtf8Json(response.Content.Headers.ContentType);
	}

	/// <summary>
	/// Reads the interface and the method a Refit client sent the request for.
	/// </summary>
	/// <param name="request">The request to read the Refit options from.</param>
	/// <param name="interfaceType">The Refit interface type, when the request carries one.</param>
	/// <param name="methodName">The name of the interface method, when the request carries it.</param>
	/// <returns><see langword="true"/> when both were found; otherwise <see langword="false"/>.</returns>
	/// <remarks>
	/// Generated clients (<c>RestService.ForGenerated</c>) set the <c>Refit.InterfaceType</c> and <c>Refit.MethodName</c> options on every request.
	/// </remarks>
	private static bool TryGetRefitMethod(HttpRequestMessage request, [NotNullWhen(true)] out Type? interfaceType, [NotNullWhen(true)] out string? methodName)
	{
		methodName = null;
		return request.Options.TryGetValue(_interfaceTypeKey, out interfaceType)
			&& request.Options.TryGetValue(_methodNameKey, out methodName)
			&& interfaceType is not null
			&& methodName is not null;
	}

	/// <summary>
	/// Determines whether a content type is JSON that the handler can rewrite: a JSON media type in UTF-8, the only encoding <see cref="Utf8JsonWriter"/> produces.
	/// </summary>
	/// <param name="contentType">The <c>Content-Type</c> of the response, or <see langword="null"/> when it has none.</param>
	/// <returns><see langword="true"/> for <c>application/json</c> and <c>+json</c> types with no charset or a UTF-8 charset.</returns>
	private static bool IsUtf8Json(MediaTypeHeaderValue? contentType)
	{
		if (contentType?.MediaType is not { } mediaType)
		{
			return false;
		}

		bool isJson = mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
			|| mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase);
		return isJson
			&& (string.IsNullOrEmpty(contentType.CharSet) || contentType.CharSet.Trim('"').Equals("utf-8", StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// Extracts the value of the <c>result</c> property of a JSON object.
	/// </summary>
	/// <param name="body">The UTF-8 response body.</param>
	/// <param name="result">The UTF-8 JSON of the <c>result</c> property, when the body is an object that has one.</param>
	/// <returns><see langword="true"/> when <paramref name="result"/> was found; <see langword="false"/> for an empty body, invalid JSON, a root that is not an object, or an object without <c>result</c>.</returns>
	private static bool TryExtractResult(byte[] body, [NotNullWhen(true)] out byte[]? result)
	{
		result = null;
		if (body.Length == 0)
		{
			return false;
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(body);
			if (document.RootElement.ValueKind != JsonValueKind.Object
				|| !document.RootElement.TryGetProperty(RESULT_PROPERTY, out JsonElement resultElement))
			{
				return false;
			}

			using MemoryStream stream = new();
			using (Utf8JsonWriter writer = new(stream))
			{
				resultElement.WriteTo(writer);
			}

			result = stream.ToArray();
			return true;
		}
		catch (JsonException)
		{
			// Not JSON after all: the body goes to the caller exactly as ServiceNow sent it
			return false;
		}
	}

	/// <summary>
	/// Replaces the content of <paramref name="response"/> with <paramref name="body"/>, keeping the original content headers except <c>Content-Length</c>.
	/// </summary>
	/// <param name="response">The response to rewrite.</param>
	/// <param name="body">The new body.</param>
	private static void ReplaceContent(HttpResponseMessage response, byte[] body)
	{
		HttpContent original = response.Content;
		ByteArrayContent replacement = new(body);
		foreach (KeyValuePair<string, IEnumerable<string>> header in original.Headers)
		{
			if (!string.Equals(header.Key, CONTENT_LENGTH_HEADER, StringComparison.OrdinalIgnoreCase))
			{
				replacement.Headers.TryAddWithoutValidation(header.Key, header.Value);
			}
		}

		response.Content = replacement;
		original.Dispose();
	}
}
