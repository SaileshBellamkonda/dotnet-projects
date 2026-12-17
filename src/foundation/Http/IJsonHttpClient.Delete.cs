// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

public partial interface IJsonHttpClient
{
	/// <summary>
	/// Performs an HTTP DELETE request to the specified path without a body and deserializes the response.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <typeparam name="TResp">The type the response body is deserialized into.</typeparam>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with its content as <typeparamref name="TResp"/>.</returns>
	/// <remarks>
	/// No body parameter: the request has an empty content, so <c>Content-Length</c> is 0, which carries the <c>Content-Type</c> of the interface.
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await client.DeleteAsync&lt;MyResponse&gt;(&quot;resource&quot;);
	/// </code>
	/// </example>
	[Delete("/{**path}")]
	Task<ApiResponse<TResp>> DeleteAsync<TResp>(string path,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TResp : class;

	/// <summary>
	/// Performs an HTTP DELETE request to the specified path without a body.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the raw <see cref="HttpResponseMessage"/>, which the caller disposes.</returns>
	/// <remarks>
	/// No body parameter: the request has an empty content, so <c>Content-Length</c> is 0, which carries the <c>Content-Type</c> of the interface.
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await client.DeleteAsync(&quot;resource&quot;);
	/// </code>
	/// </example>
	[Delete("/{**path}")]
	Task<HttpResponseMessage> DeleteAsync(string path,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Performs an HTTP DELETE request to the specified path with a typed body and deserializes the response.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The body of the request, as <typeparamref name="TReq"/>.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <typeparam name="TReq">The type of the request body.</typeparam>
	/// <typeparam name="TResp">The type the response body is deserialized into.</typeparam>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with its content as <typeparamref name="TResp"/>.</returns>
	/// <remarks>
	/// A body in a DELETE request is unusual; use this only for an API that asks for it.
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await client.DeleteAsync&lt;MyRequest, MyResponse&gt;(&quot;resource&quot;, request);
	/// </code>
	/// </example>
	[Delete("/{**path}")]
	Task<ApiResponse<TResp>> DeleteAsync<TReq, TResp>(string path,
		[Body] TReq body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Performs an HTTP DELETE request to the specified path with a typed body.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The body of the request, as <typeparamref name="TReq"/>.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <typeparam name="TReq">The type of the request body.</typeparam>
	/// <returns>A <see cref="Task{TResult}"/> that returns the raw <see cref="HttpResponseMessage"/>, which the caller disposes.</returns>
	/// <remarks>
	/// A body in a DELETE request is unusual; use this only for an API that asks for it.
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await client.DeleteAsync(&quot;resource&quot;, request);
	/// </code>
	/// </example>
	[Delete("/{**path}")]
	Task<HttpResponseMessage> DeleteAsync<TReq>(string path,
		[Body] TReq body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class;

	/// <summary>
	/// Performs an HTTP DELETE request to the specified path with a <see cref="JsonNode"/> body.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The JSON body of the request.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the raw <see cref="HttpResponseMessage"/>, which the caller disposes.</returns>
	/// <remarks>
	/// A body in a DELETE request is unusual; use this only for an API that asks for it.
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await client.DeleteAsync(&quot;resource&quot;, node);
	/// </code>
	/// </example>
	[Delete("/{**path}")]
	Task<HttpResponseMessage> DeleteAsync(string path,
		[Body] JsonNode body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default);
}
