// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Http;

/// <summary>
/// Reads and writes typed values over an <see cref="HttpClient"/>.
/// </summary>
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "A relative address is a string, as with the methods of HttpClient.")]
public static class HttpClientLodeExtensions
{
	/// <summary>Gets a value.</summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="client">The client.</param>
	/// <param name="requestUri">The address.</param>
	/// <param name="context">The context that holds the metadata of the type.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the value.</returns>
	/// <exception cref="LodeHttpException">Thrown when the response fails, or its body cannot be read or bound.</exception>
	public static Task<T> GetFromLodeAsync<T>(this HttpClient client, string? requestUri, LodeSerializerContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(context);
		return GetAsync(client, requestUri, context, cancellationToken);

		static async Task<T> GetAsync(HttpClient client, string? requestUri, LodeSerializerContext context, CancellationToken cancellationToken)
		{
			// With ResponseHeadersRead the timeout of the client ends when the headers arrive, so the whole call is bounded here.
			using CancellationTokenSource timed = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			if (client.Timeout != Timeout.InfiniteTimeSpan)
			{
				timed.CancelAfter(client.Timeout);
			}

			using HttpRequestMessage request = Request(HttpMethod.Get, requestUri, null);
			using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timed.Token).ConfigureAwait(false);
			return await response.ReadFromLodeAsync<T>(context, timed.Token).ConfigureAwait(false);
		}
	}

	/// <summary>Posts a value.</summary>
	/// <typeparam name="T">The declared type of the value.</typeparam>
	/// <param name="client">The client.</param>
	/// <param name="requestUri">The address.</param>
	/// <param name="value">The value.</param>
	/// <param name="context">The context that holds the metadata of the type.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response, whose body has not been read.</returns>
	/// <remarks>The timeout of the client ends when the headers arrive; the token passed to the read bounds the body.</remarks>
	public static Task<HttpResponseMessage> PostAsLodeAsync<T>(this HttpClient client, string? requestUri, T value, LodeSerializerContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(context);
		return PostAsync(client, requestUri, value, context, cancellationToken);

		static async Task<HttpResponseMessage> PostAsync(HttpClient client, string? requestUri, T value, LodeSerializerContext context, CancellationToken cancellationToken)
		{
			using HttpRequestMessage request = Request(HttpMethod.Post, requestUri, new LodeContent<T>(value, context));
			return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Reads the value of a response.</summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="response">The response.</param>
	/// <param name="context">The context that holds the metadata of the type.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the value.</returns>
	/// <exception cref="LodeHttpException">Thrown when the response fails, or its body cannot be read or bound.</exception>
	public static Task<T> ReadFromLodeAsync<T>(this HttpResponseMessage response, LodeSerializerContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(response);
		ArgumentNullException.ThrowIfNull(context);
		return ReadValueAsync(response, context, cancellationToken);

		static async Task<T> ReadValueAsync(HttpResponseMessage response, LodeSerializerContext context, CancellationToken cancellationToken)
		{
			LodeDeserializeResult<T> read = await response.ReadLodeResultAsync<T>(context, cancellationToken).ConfigureAwait(false);

			// A result that is returned has succeeded, so it holds the value.
			return read.Value!;
		}
	}

	/// <summary>Reads the value of a response together with its warnings.</summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="response">The response.</param>
	/// <param name="context">The context that holds the metadata of the type.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the value and the warnings, such as <c>GBLD0515</c>.</returns>
	/// <exception cref="LodeHttpException">Thrown when the response fails, or its body cannot be read or bound.</exception>
	public static Task<LodeDeserializeResult<T>> ReadLodeResultAsync<T>(this HttpResponseMessage response, LodeSerializerContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(response);
		ArgumentNullException.ThrowIfNull(context);
		return ReadAsync(response, context, cancellationToken);

		static async Task<LodeDeserializeResult<T>> ReadAsync(HttpResponseMessage response, LodeSerializerContext context, CancellationToken cancellationToken)
			=> response.IsSuccessStatusCode
				? await LodeResponseReader.ReadAsync<T>(response.Content, response.StatusCode, context, cancellationToken).ConfigureAwait(false)
				: throw await LodeResponseReader.FailureAsync(response, context, cancellationToken).ConfigureAwait(false);
	}

	private static HttpRequestMessage Request(HttpMethod method, string? requestUri, HttpContent? content)
	{
		HttpRequestMessage request = new(method, requestUri) { Content = content };
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(LodeMediaType.NAME));
		return request;
	}
}
