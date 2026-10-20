// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// A hand-written <see cref="IJsonHttpClient"/> that records every call to the methods the activities use, those without a body and those with a <see cref="JsonNode"/> one, and answers each with a configurable response.
/// </summary>
/// <remarks>The generic methods are not used by the activities and throw <see cref="NotSupportedException"/>.</remarks>
internal sealed class FakeJsonHttpClient : IJsonHttpClient
{
	/// <summary>Gets the calls received so far, in order.</summary>
	public List<RecordedCall> Calls { get; } = [];

	/// <summary>Gets or sets the function that builds the response for a call; it may throw to simulate a transport failure. The default answers <c>200 OK</c> with an empty JSON object.</summary>
	public Func<RecordedCall, HttpResponseMessage> Respond { get; set; } = static _ => JsonResponse(HttpStatusCode.OK, "{}");

	/// <summary>
	/// Creates a response with a JSON body.
	/// </summary>
	/// <param name="statusCode">The status code.</param>
	/// <param name="json">The raw body text.</param>
	/// <returns>The response; the caller (the activity) owns and disposes it.</returns>
	public static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json)
		=> new(statusCode) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

	/// <inheritdoc/>
	public Task<HttpResponseMessage> GetAsync(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke("GET", path, null, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> GetAsync(string path, JsonNode body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke("GET", path, body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PostAsync(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke("POST", path, null, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PostAsync(string path, JsonNode body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke("POST", path, body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PutAsync(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke("PUT", path, null, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PutAsync(string path, JsonNode body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke("PUT", path, body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PatchAsync(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke("PATCH", path, null, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PatchAsync(string path, JsonNode body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke("PATCH", path, body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> DeleteAsync(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke("DELETE", path, null, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> DeleteAsync(string path, JsonNode body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke("DELETE", path, body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> GetAsync<TResp>(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TResp : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> GetAsync<TReq, TResp>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class where TResp : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<HttpResponseMessage> GetAsync<TReq>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> PostAsync<TResp>(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TResp : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> PostAsync<TReq, TResp>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class where TResp : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PostAsync<TReq>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> PutAsync<TResp>(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TResp : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> PutAsync<TReq, TResp>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class where TResp : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PutAsync<TReq>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> PatchAsync<TResp>(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TResp : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> PatchAsync<TReq, TResp>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class where TResp : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PatchAsync<TReq>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> DeleteAsync<TResp>(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TResp : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> DeleteAsync<TReq, TResp>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class where TResp : class => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<HttpResponseMessage> DeleteAsync<TReq>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class => throw new NotSupportedException();

	private Task<HttpResponseMessage> Invoke(string verb, string path, JsonNode? body, IDictionary<string, string>? query, IDictionary<string, string>? headers, CancellationToken cancellationToken)
	{
		RecordedCall call = new(verb, path, body, query, headers, cancellationToken);
		Calls.Add(call);
		return Task.FromResult(Respond(call));
	}

	/// <summary>
	/// One call the activity made to the client.
	/// </summary>
	/// <param name="Verb">The HTTP verb of the overload that was called.</param>
	/// <param name="Path">The path argument.</param>
	/// <param name="Body">The body argument.</param>
	/// <param name="Query">The query argument, as passed.</param>
	/// <param name="Headers">The headers argument, as passed.</param>
	/// <param name="CancellationToken">The cancellation token argument.</param>
	internal sealed record RecordedCall(string Verb, string Path, JsonNode? Body, IDictionary<string, string>? Query, IDictionary<string, string>? Headers, CancellationToken CancellationToken);
}
