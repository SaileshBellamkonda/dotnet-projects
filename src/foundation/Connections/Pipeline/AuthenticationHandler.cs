// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;

namespace GoldBull.Connections.Pipeline;

/// <summary>
/// Calls the authenticator of a connection for each attempt, as the innermost handler, so that what it signs is what is sent. The body is in memory when
/// it does. An answer 401 that the authenticator has new credentials for is followed by one more send.
/// </summary>
/// <param name="connection">The connection.</param>
/// <param name="authenticator">The authenticator of its kind.</param>
/// <param name="rate">The rate of the connection, which the send after new credentials counts against.</param>
internal sealed class AuthenticationHandler(ConnectionDefinition connection, IConnectionAuthenticator authenticator, RateGate? rate) : DelegatingHandler
{
	/// <summary>
	/// What the authenticator added to a request, name and value, over all its attempts. The request itself is restored after each one, so a redaction
	/// of a sent request reads it here.
	/// </summary>
	public static readonly HttpRequestOptionsKey<List<KeyValuePair<string, string>>> Added = new("GoldBull.Connections.Added");

	private const int MAX_BODY_BYTES = 4 * 1024 * 1024;

	/// <inheritdoc />
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		if (request.Content is { } content)
		{
			await BufferAsync(content, cancellationToken).ConfigureAwait(false);
		}

		// What the authenticator adds is taken off again, so that each attempt is signed over the request of the caller
		Uri? address = request.RequestUri;
		KeyValuePair<string, string[]>[] headers = Copy(request.Headers);
		KeyValuePair<string, string[]>[] contentHeaders = Copy(request.Content?.Headers);
		try
		{
			await AuthenticateAsync(request, cancellationToken).ConfigureAwait(false);
			Remember();
			HttpResponseMessage response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
			if (!await SendsAgainAsync(request, response, cancellationToken).ConfigureAwait(false))
			{
				return response;
			}

			response.Dispose();
			Restore();
			if (rate is not null)
			{
				await rate.WaitAsync(cancellationToken).ConfigureAwait(false);
			}

			await AuthenticateAsync(request, cancellationToken).ConfigureAwait(false);
			Remember();
			return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			Restore();
		}

		void Remember()
		{
			if (!request.Options.TryGetValue(Added, out List<KeyValuePair<string, string>>? added))
			{
				request.Options.Set(Added, added = []);
			}

			Differences(headers, request.Headers, added);
			Differences(contentHeaders, request.Content?.Headers, added);
			if (address is not null && request.RequestUri is { } sent && sent != address)
			{
				string[] before = address.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
				foreach (string parameter in sent.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Except(before))
				{
					string[] parts = parameter.Split('=', 2);
					if (parts.Length > 1)
					{
						added.Add(KeyValuePair.Create(parts[0], Uri.UnescapeDataString(parts[1])));
					}
				}
			}
		}

		void Restore()
		{
			request.RequestUri = address;
			Put(request.Headers, headers);
			Put(request.Content?.Headers, contentHeaders);
		}
	}

	/// <inheritdoc />
	protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
		throw new NotSupportedException("The client of a connection sends asynchronously only.");

	private async Task BufferAsync(HttpContent content, CancellationToken cancellationToken)
	{
		try
		{
			await content.LoadIntoBufferAsync(MAX_BODY_BYTES, cancellationToken).ConfigureAwait(false);
		}
		catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
		{
			throw new ConnectionException(connection.Name, ConnectionFailureReason.RequestRefused);
		}

		// A content that the caller had buffered already was not measured above
		if (content.Headers.ContentLength > MAX_BODY_BYTES)
		{
			throw new ConnectionException(connection.Name, ConnectionFailureReason.RequestRefused);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The exception of an authenticator can quote a header value.")]
	private async Task AuthenticateAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		try
		{
			await authenticator.AuthenticateAsync(request, connection, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!Passes(exception, cancellationToken))
		{
			throw new ConnectionException(connection.Name, ConnectionFailureReason.SecretUnavailable);
		}
	}

	// The values that are there now and were not before
	private static void Differences(KeyValuePair<string, string[]>[] before, HttpHeaders? now, List<KeyValuePair<string, string>> added)
	{
		foreach (KeyValuePair<string, string[]> header in Copy(now))
		{
			string[] kept = before.FirstOrDefault(entry => entry.Key.Equals(header.Key, StringComparison.OrdinalIgnoreCase)).Value ?? [];
			added.AddRange(header.Value.Except(kept, StringComparer.Ordinal).Select(value => KeyValuePair.Create(header.Key, value)));
		}
	}

	private static KeyValuePair<string, string[]>[] Copy(HttpHeaders? headers) =>
		headers is null ? [] : [.. headers.NonValidated.Select(static header => KeyValuePair.Create(header.Key, header.Value.ToArray()))];

	private static void Put(HttpHeaders? headers, KeyValuePair<string, string[]>[] kept)
	{
		if (headers is null)
		{
			return;
		}

		headers.Clear();
		foreach (KeyValuePair<string, string[]> header in kept)
		{
			_ = headers.TryAddWithoutValidation(header.Key, header.Value);
		}
	}

	// Once for a request, whatever its attempts are answered with
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The exception of an authenticator can quote a header value.")]
	private async Task<bool> SendsAgainAsync(HttpRequestMessage request, HttpResponseMessage response, CancellationToken cancellationToken)
	{
		if (response.StatusCode != HttpStatusCode.Unauthorized
			|| (request.Options.TryGetValue(ConnectionRequestOptions.RetryMode, out ConnectionRetryMode mode) && mode == ConnectionRetryMode.Never)
			|| (request.Options.TryGetValue(RetryHandler.Reauthenticated, out bool done) && done))
		{
			return false;
		}

		try
		{
			bool again = await authenticator.OnRejectedAsync(response, connection, cancellationToken).ConfigureAwait(false);
			request.Options.Set(RetryHandler.Reauthenticated, again);
			return again;
		}
		catch (Exception exception) when (!Passes(exception, cancellationToken))
		{
			response.Dispose();
			throw new ConnectionException(connection.Name, ConnectionFailureReason.SecretUnavailable);
		}
		catch
		{
			response.Dispose();
			throw;
		}
	}

	// The built in kinds name a setting that is wrong and never a value, which an operator needs to read
	private bool Passes(Exception exception, CancellationToken cancellationToken) =>
		exception is ConnectionException
		|| (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
		|| (exception is InvalidOperationException && authenticator.GetType().Assembly == typeof(AuthenticationHandler).Assembly);
}
