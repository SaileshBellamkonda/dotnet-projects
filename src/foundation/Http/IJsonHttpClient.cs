// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

/// <summary>
/// Defines a Refit-based HTTP client interface for JSON REST API operations.
/// </summary>
/// <remarks>
/// <para>
/// Every verb has methods without a body, which have no <c>body</c> parameter, and methods with a required one: a typed object, or a <see cref="JsonNode"/>.
/// A caller that may or may not have a body chooses the method; a body is never <see langword="null"/>.
/// Methods return the raw <see cref="HttpResponseMessage"/> or an <see cref="ApiResponse{T}"/> with a deserialized content.
/// </para>
/// <para>
/// The query comes first after the path in a method without a body: pass it by name (<c>query:</c>).
/// A dictionary passed by position is the body when its type is a concrete class, and the call does not compile when it is typed as
/// <see cref="IDictionary{TKey, TValue}"/> of strings.
/// </para>
/// <para>
/// A path is relative to the base address of the client. A client registered by <see cref="HttpServiceCollectionExtensions.AddJsonHttpClient"/>
/// removes leading <c>/</c> characters from it, so no path makes the request leave the host of the base address. A path with a
/// <c>.</c> or <c>..</c> segment fails the call with <see cref="ArgumentException"/>, and no request is sent.
/// </para>
/// <para>
/// Which types can be sent and read depends on the settings of the registration: see
/// <see cref="HttpServiceCollectionExtensions.AddJsonHttpClient"/>.
/// </para>
/// </remarks>
/// <seealso href="https://github.com/reactiveui/refit">Refit Documentation</seealso>
/// <seealso href="https://learn.microsoft.com/dotnet/api/system.net.http.httpclient">HttpClient API</seealso>
/// <seealso href="https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/use-dom">System.Text.Json DOM</seealso>
[Headers("Accept: application/json", "Content-Type: application/json")]
public interface IJsonHttpClient
{
	/// <summary>
	/// Performs an HTTP GET request to the specified path without a body and deserializes the response.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <typeparam name="TResp">The type the response body is deserialized into.</typeparam>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with its content as <typeparamref name="TResp"/>.</returns>
	/// <remarks>
	/// No body parameter: the request has no content and no <c>Content-Type</c>.
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await client.GetAsync&lt;MyResponse&gt;(&quot;resource&quot;);
	/// </code>
	/// </example>
	[Get("/{**path}")]
	Task<ApiResponse<TResp>> GetAsync<TResp>(string path,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TResp : class;

	/// <summary>
	/// Performs an HTTP GET request to the specified path without a body.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the raw <see cref="HttpResponseMessage"/>, which the caller disposes.</returns>
	/// <remarks>
	/// No body parameter: the request has no content and no <c>Content-Type</c>.
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await client.GetAsync(&quot;resource&quot;);
	/// </code>
	/// </example>
	[Get("/{**path}")]
	Task<HttpResponseMessage> GetAsync(string path,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Performs an HTTP GET request to the specified path with a typed body and deserializes the response.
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
	/// A body in a GET request is unusual; use this only for an API that asks for it.
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await client.GetAsync&lt;MyRequest, MyResponse&gt;(&quot;resource&quot;, request);
	/// </code>
	/// </example>
	[Get("/{**path}")]
	Task<ApiResponse<TResp>> GetAsync<TReq, TResp>(string path,
		[Body] TReq body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Performs an HTTP GET request to the specified path with a typed body.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The body of the request, as <typeparamref name="TReq"/>.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <typeparam name="TReq">The type of the request body.</typeparam>
	/// <returns>A <see cref="Task{TResult}"/> that returns the raw <see cref="HttpResponseMessage"/>, which the caller disposes.</returns>
	/// <remarks>
	/// A body in a GET request is unusual; use this only for an API that asks for it.
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await client.GetAsync(&quot;resource&quot;, request);
	/// </code>
	/// </example>
	[Get("/{**path}")]
	Task<HttpResponseMessage> GetAsync<TReq>(string path,
		[Body] TReq body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class;

	/// <summary>
	/// Performs an HTTP GET request to the specified path with a <see cref="JsonNode"/> body.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The JSON body of the request.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the raw <see cref="HttpResponseMessage"/>, which the caller disposes.</returns>
	/// <remarks>
	/// A body in a GET request is unusual; use this only for an API that asks for it.
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await client.GetAsync(&quot;resource&quot;, node);
	/// </code>
	/// </example>
	[Get("/{**path}")]
	Task<HttpResponseMessage> GetAsync(string path,
		[Body] JsonNode body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Performs an HTTP POST request to the specified path without a body and deserializes the response.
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
	/// var response = await client.PostAsync&lt;MyResponse&gt;(&quot;resource&quot;);
	/// </code>
	/// </example>
	[Post("/{**path}")]
	Task<ApiResponse<TResp>> PostAsync<TResp>(string path,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TResp : class;

	/// <summary>
	/// Performs an HTTP POST request to the specified path without a body.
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
	/// var response = await client.PostAsync(&quot;resource&quot;);
	/// </code>
	/// </example>
	[Post("/{**path}")]
	Task<HttpResponseMessage> PostAsync(string path,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Performs an HTTP POST request to the specified path with a typed body and deserializes the response.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The body of the request, as <typeparamref name="TReq"/>.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <typeparam name="TReq">The type of the request body.</typeparam>
	/// <typeparam name="TResp">The type the response body is deserialized into.</typeparam>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with its content as <typeparamref name="TResp"/>.</returns>
	/// <example>
	/// <code>
	/// var response = await client.PostAsync&lt;MyRequest, MyResponse&gt;(&quot;resource&quot;, request);
	/// </code>
	/// </example>
	[Post("/{**path}")]
	Task<ApiResponse<TResp>> PostAsync<TReq, TResp>(string path,
		[Body] TReq body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Performs an HTTP POST request to the specified path with a typed body.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The body of the request, as <typeparamref name="TReq"/>.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <typeparam name="TReq">The type of the request body.</typeparam>
	/// <returns>A <see cref="Task{TResult}"/> that returns the raw <see cref="HttpResponseMessage"/>, which the caller disposes.</returns>
	/// <example>
	/// <code>
	/// var response = await client.PostAsync(&quot;resource&quot;, request);
	/// </code>
	/// </example>
	[Post("/{**path}")]
	Task<HttpResponseMessage> PostAsync<TReq>(string path,
		[Body] TReq body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class;

	/// <summary>
	/// Performs an HTTP POST request to the specified path with a <see cref="JsonNode"/> body.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The JSON body of the request.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the raw <see cref="HttpResponseMessage"/>, which the caller disposes.</returns>
	/// <example>
	/// <code>
	/// var response = await client.PostAsync(&quot;resource&quot;, node);
	/// </code>
	/// </example>
	[Post("/{**path}")]
	Task<HttpResponseMessage> PostAsync(string path,
		[Body] JsonNode body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Performs an HTTP PUT request to the specified path without a body and deserializes the response.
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
	/// var response = await client.PutAsync&lt;MyResponse&gt;(&quot;resource&quot;);
	/// </code>
	/// </example>
	[Put("/{**path}")]
	Task<ApiResponse<TResp>> PutAsync<TResp>(string path,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TResp : class;

	/// <summary>
	/// Performs an HTTP PUT request to the specified path without a body.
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
	/// var response = await client.PutAsync(&quot;resource&quot;);
	/// </code>
	/// </example>
	[Put("/{**path}")]
	Task<HttpResponseMessage> PutAsync(string path,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Performs an HTTP PUT request to the specified path with a typed body and deserializes the response.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The body of the request, as <typeparamref name="TReq"/>.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <typeparam name="TReq">The type of the request body.</typeparam>
	/// <typeparam name="TResp">The type the response body is deserialized into.</typeparam>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with its content as <typeparamref name="TResp"/>.</returns>
	/// <example>
	/// <code>
	/// var response = await client.PutAsync&lt;MyRequest, MyResponse&gt;(&quot;resource&quot;, request);
	/// </code>
	/// </example>
	[Put("/{**path}")]
	Task<ApiResponse<TResp>> PutAsync<TReq, TResp>(string path,
		[Body] TReq body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Performs an HTTP PUT request to the specified path with a typed body.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The body of the request, as <typeparamref name="TReq"/>.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <typeparam name="TReq">The type of the request body.</typeparam>
	/// <returns>A <see cref="Task{TResult}"/> that returns the raw <see cref="HttpResponseMessage"/>, which the caller disposes.</returns>
	/// <example>
	/// <code>
	/// var response = await client.PutAsync(&quot;resource&quot;, request);
	/// </code>
	/// </example>
	[Put("/{**path}")]
	Task<HttpResponseMessage> PutAsync<TReq>(string path,
		[Body] TReq body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class;

	/// <summary>
	/// Performs an HTTP PUT request to the specified path with a <see cref="JsonNode"/> body.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The JSON body of the request.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the raw <see cref="HttpResponseMessage"/>, which the caller disposes.</returns>
	/// <example>
	/// <code>
	/// var response = await client.PutAsync(&quot;resource&quot;, node);
	/// </code>
	/// </example>
	[Put("/{**path}")]
	Task<HttpResponseMessage> PutAsync(string path,
		[Body] JsonNode body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Performs an HTTP PATCH request to the specified path without a body and deserializes the response.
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
	/// var response = await client.PatchAsync&lt;MyResponse&gt;(&quot;resource&quot;);
	/// </code>
	/// </example>
	[Patch("/{**path}")]
	Task<ApiResponse<TResp>> PatchAsync<TResp>(string path,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TResp : class;

	/// <summary>
	/// Performs an HTTP PATCH request to the specified path without a body.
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
	/// var response = await client.PatchAsync(&quot;resource&quot;);
	/// </code>
	/// </example>
	[Patch("/{**path}")]
	Task<HttpResponseMessage> PatchAsync(string path,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Performs an HTTP PATCH request to the specified path with a typed body and deserializes the response.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The body of the request, as <typeparamref name="TReq"/>.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <typeparam name="TReq">The type of the request body.</typeparam>
	/// <typeparam name="TResp">The type the response body is deserialized into.</typeparam>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with its content as <typeparamref name="TResp"/>.</returns>
	/// <example>
	/// <code>
	/// var response = await client.PatchAsync&lt;MyRequest, MyResponse&gt;(&quot;resource&quot;, request);
	/// </code>
	/// </example>
	[Patch("/{**path}")]
	Task<ApiResponse<TResp>> PatchAsync<TReq, TResp>(string path,
		[Body] TReq body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Performs an HTTP PATCH request to the specified path with a typed body.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The body of the request, as <typeparamref name="TReq"/>.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <typeparam name="TReq">The type of the request body.</typeparam>
	/// <returns>A <see cref="Task{TResult}"/> that returns the raw <see cref="HttpResponseMessage"/>, which the caller disposes.</returns>
	/// <example>
	/// <code>
	/// var response = await client.PatchAsync(&quot;resource&quot;, request);
	/// </code>
	/// </example>
	[Patch("/{**path}")]
	Task<HttpResponseMessage> PatchAsync<TReq>(string path,
		[Body] TReq body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class;

	/// <summary>
	/// Performs an HTTP PATCH request to the specified path with a <see cref="JsonNode"/> body.
	/// </summary>
	/// <param name="path">The relative path for the request (can include path segments).</param>
	/// <param name="body">The JSON body of the request.</param>
	/// <param name="query">Optional query string parameters to append to the URL.</param>
	/// <param name="headers">Optional HTTP headers to include with the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the raw <see cref="HttpResponseMessage"/>, which the caller disposes.</returns>
	/// <example>
	/// <code>
	/// var response = await client.PatchAsync(&quot;resource&quot;, node);
	/// </code>
	/// </example>
	[Patch("/{**path}")]
	Task<HttpResponseMessage> PatchAsync(string path,
		[Body] JsonNode body,
		[Query] IDictionary<string, string>? query = null,
		[HeaderCollection] IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default);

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
