// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;

namespace GoldBull.NetTiller.Inventory;

// One request: the credential, the retries, the status and the body. No exception of the handler, of the connection or of the credential provider leaves here,
// because its text can name the address or the credential.
public sealed partial class InventoryRestReader
{
	private const int READ_BUFFER = 16 * 1024;

	// Gives the body of a successful answer.
	private async Task<ReadOnlyMemory<byte>> GetAsync(Uri address, CancellationToken listing, CancellationToken caller)
	{
		for (int attempt = 0; ; attempt++)
		{
			TimeSpan delay;
			using (CancellationTokenSource requestLimit = new(_requestTimeout, _time))
			using (CancellationTokenSource request = CancellationTokenSource.CreateLinkedTokenSource(listing, requestLimit.Token))
			{
				try
				{
					using HttpResponseMessage response = await SendAsync(address, request.Token).ConfigureAwait(false);
					CheckOrigin(response);
					if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
					{
						throw new InventoryAuthenticationException();
					}

					if (response.IsSuccessStatusCode)
					{
						return await ReadBodyAsync(response.Content, request.Token).ConfigureAwait(false);
					}

					if (attempt >= _maxRetries || response.StatusCode is not (HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway
						or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout))
					{
						throw new HttpRequestException(
							string.Create(CultureInfo.InvariantCulture, $"The inventory server answered with status {(int)response.StatusCode}."),
							null,
							response.StatusCode);
					}

					delay = DelayBeforeRetry(response.Headers.RetryAfter, attempt);
				}
				catch (OperationCanceledException)
				{
					ThrowIfEnded(request.Token, caller);

					// Not cancelled by the reader: the handler gave up on its own.
					throw ConnectionFailed();
				}
			}

			// Nothing completes the task, so the wait ends at its limit or with the token.
			await new TaskCompletionSource().Task.WaitAsync(delay, _time, listing).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			ThrowIfEnded(listing, caller);
		}
	}

	// A token of the reader that is cancelled means a passed time limit, unless the caller cancelled.
	private static void ThrowIfEnded(CancellationToken token, CancellationToken caller)
	{
		caller.ThrowIfCancellationRequested();
		if (token.IsCancellationRequested)
		{
			throw new TimeoutException("The inventory server did not answer in time.");
		}
	}

	private static HttpRequestException ConnectionFailed() => new("The request to the inventory server failed.");

	// A handler, a stream or a provider of a host need not observe its token, so the wait ends with the token all the same. What arrives later is released.
	private static async Task<T> UnlessCancelledAsync<T>(Task<T> task, CancellationToken cancellationToken)
	{
		try
		{
			return await task.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			_ = task.ContinueWith(
				static late =>
				{
					if (late.IsCompletedSuccessfully)
					{
						(late.Result as IDisposable)?.Dispose();
					}
					else
					{
						// Read, so that a late failure does not count as unobserved.
						_ = late.Exception;
					}
				},
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
			throw;
		}
	}

	private async Task<HttpResponseMessage> SendAsync(Uri address, CancellationToken cancellationToken)
	{
		string authorization = await ReadAuthorizationAsync(cancellationToken).ConfigureAwait(false);
		using HttpRequestMessage request = new(HttpMethod.Get, address);
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
		_ = request.Headers.TryAddWithoutValidation("Authorization", authorization);

		try
		{
			return await UnlessCancelledAsync(_client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken), cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			throw ConnectionFailed();
		}
	}

	private async Task<string> ReadAuthorizationAsync(CancellationToken cancellationToken)
	{
		string? value;
		try
		{
			value = await UnlessCancelledAsync(_authorization(cancellationToken).AsTask(), cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not (OperationCanceledException or InventoryAuthenticationException))
		{
			throw new InvalidOperationException("The credential of the inventory source could not be read.");
		}

		// A line end would add a header, and the failure for another character would quote the value.
		return !string.IsNullOrWhiteSpace(value) && value.All(static c => c is >= ' ' and <= '~')
			? value
			: throw new InvalidOperationException("The credential of the inventory source is empty or holds a character that a header cannot carry.");
	}

	// A supplied handler that followed a redirect after all shows it by the request of its answer.
	private void CheckOrigin(HttpResponseMessage response)
	{
		if (response.RequestMessage?.RequestUri is { } answered
			&& Uri.Compare(answered, _baseAddress, UriComponents.SchemeAndServer, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) != 0)
		{
			throw new HttpRequestException("The request to the inventory server was answered from another address.");
		}
	}

	private TimeSpan DelayBeforeRetry(RetryConditionHeaderValue? retryAfter, int attempt)
	{
		TimeSpan? asked = retryAfter?.Delta ?? (retryAfter?.Date - _time.GetUtcNow());
		TimeSpan delay = asked is { } wait && wait > TimeSpan.Zero ? wait : TimeSpan.FromSeconds(1 << Math.Min(attempt, 5));

		return delay < _maxRetryDelay ? delay : _maxRetryDelay;
	}

	// Counts what is read, whatever length the answer states.
	private async Task<ReadOnlyMemory<byte>> ReadBodyAsync(HttpContent content, CancellationToken cancellationToken)
	{
		MemoryStream body = new();
		bool tooLarge = false;
		try
		{
			using Stream stream = await UnlessCancelledAsync(content.ReadAsStreamAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
			byte[] buffer = new byte[READ_BUFFER];
			int read;
			while (!tooLarge && (read = await UnlessCancelledAsync(stream.ReadAsync(buffer, cancellationToken).AsTask(), cancellationToken).ConfigureAwait(false)) > 0)
			{
				tooLarge = read > _maxResponseBytes - body.Length;
				if (!tooLarge)
				{
					await body.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
				}
			}
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// Also a failure as bad data: a stream of a supplied handler can say anything.
			throw ConnectionFailed();
		}

		return tooLarge
			? throw new InvalidDataException("An answer of the inventory server is larger than the source takes.")
			: body.GetBuffer().AsMemory(0, (int)body.Length);
	}
}
