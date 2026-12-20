// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The connection of an endpoint lease: the exchange with one device and the path of its RESTCONF root resource (RFC 8040 section 3.1), which is found once for the life of the connection.
/// </summary>
/// <param name="exchange">The exchange, which the connection disposes.</param>
/// <param name="origin">The scheme, host and port of the device.</param>
/// <param name="rootPath">The path of the root resource.</param>
internal sealed class RestConfConnection(IRestConfExchange exchange, string origin, string rootPath) : IAsyncDisposable
{
	private long _sequence;

	/// <summary>Gets the path of the root resource.</summary>
	/// <value>The <see cref="RestConfOptions.RootPath"/> of the domain, or else the one that the device named.</value>
	internal string RootPath => rootPath;

	/// <summary>Gets or sets the client that opened the connection for a lease.</summary>
	internal object? Owner { get; set; }

	/// <summary>Gets or sets the logger that records what the device answers; none until a client opened the connection.</summary>
	internal ILogger Logger { get; set; } = NullLogger.Instance;

	/// <summary>Gets or sets the YANG library that was read over this connection, so that it is read once.</summary>
	internal RestConfCapabilities? Library { get; set; }

	/// <summary>Gets or sets what makes the masker of a failure: the secrets of the credential domain and of the credentials of this connection, with those of a request.</summary>
	/// <value><see langword="null"/> for a connection that no client opened, whose error bodies are left unread.</value>
	internal Func<IReadOnlyList<string>, SecretMasker>? Secrets { get; set; }

	/// <summary>Creates the connection to a device, and asks it for its root when none is configured.</summary>
	/// <param name="exchange">The exchange, which the connection disposes; it is disposed at once when the root is not found.</param>
	/// <param name="origin">The scheme, host and port of the device.</param>
	/// <param name="rootPath">The configured path of the root resource, or <see langword="null"/> to discover it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the connection.</returns>
	/// <inheritdoc cref="RestConfRootDiscovery.DiscoverAsync" path="/exception"/>
	internal static async Task<RestConfConnection> OpenAsync(IRestConfExchange exchange, string origin, string? rootPath, CancellationToken cancellationToken)
	{
		bool opened = false;
		try
		{
			RestConfConnection connection = new(exchange, origin, rootPath ?? await RestConfRootDiscovery.DiscoverAsync(exchange, origin, cancellationToken).ConfigureAwait(false));
			opened = true;
			return connection;
		}
		finally
		{
			if (!opened)
			{
				exchange.Dispose();
			}
		}
	}

	/// <summary>Sends a request to the device.</summary>
	/// <param name="method">The method.</param>
	/// <param name="resource">The path of the resource from the root of the server, percent-encoded, with the query when there is one.</param>
	/// <param name="headers">The headers.</param>
	/// <param name="body">The body, or empty.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <param name="recorder">What writes the request and the answer to the transcript of the operation, or <see langword="null"/> for a request that belongs to no operation.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer, whatever its status.</returns>
	/// <inheritdoc cref="IRestConfExchange.SendAsync" path="/exception"/>
	internal async Task<RestConfMessage> SendAsync(
		HttpMethod method, string resource, IReadOnlyDictionary<string, string> headers, ReadOnlyMemory<byte> body, CancellationToken cancellationToken, RestConfTranscriptRecorder? recorder = null)
	{
		RestConfMessage answer;
		try
		{
			Task<RestConfMessage> Send() => exchange.SendAsync(new() { Method = method, Address = new Uri(origin + resource), Headers = headers, Body = body }, cancellationToken);
			answer = await (recorder is null ? Send() : recorder.ExchangeAsync(NextCorrelation(), method, resource, headers, body, Send)).ConfigureAwait(false);
		}
		catch (DeviceOutputLimitExceededException)
		{
			RestConfLog.ResponseLimitExceeded(Logger, origin);
			throw;
		}
		catch (NetTillerException ex)
		{
			string outcome = ex.GetType().Name;
			RestConfLog.RequestFailed(Logger, origin, outcome);
			throw;
		}

		// Only the method, the status and the endpoint are written: the path, the headers and the bodies can name data or hold secrets.
		if (answer.BodyFailure is DeviceOutputLimitExceededException)
		{
			RestConfLog.ResponseLimitExceeded(Logger, origin);
		}

		if (answer.StatusCode is >= 300 and < 400)
		{
			RestConfLog.RedirectNotFollowed(Logger, origin, method.Method, answer.StatusCode);
		}
		else if (answer.StatusCode >= 400)
		{
			RestConfLog.RequestRefused(Logger, origin, method.Method, answer.StatusCode);
		}

		return answer;
	}

	// What ties the answer of a request to it in the transcript: a number, from one for the first request of the lease.
	private string NextCorrelation() => Interlocked.Increment(ref _sequence).ToString(CultureInfo.InvariantCulture);

	/// <summary>Creates what masks a text that the device sent about a request. The secrets are gathered only when a text is masked.</summary>
	/// <param name="request">The secrets of the request, <see langword="null"/> for one without a body, which return <see langword="null"/> when there are more than can be masked within bounds.</param>
	/// <returns>The masking, which returns <see langword="null"/> for every text when the request has too many secrets, or <see langword="null"/> when the connection knows no secrets.</returns>
	internal Func<string, string?>? MaskWith(Func<IReadOnlyList<string>?>? request = null)
	{
		if (Secrets is not { } secrets)
		{
			return null;
		}

		Lazy<SecretMasker?> masker = new(() => (request is null ? [] : request()) is { } held ? secrets(held) : null);
		return text => masker.Value?.Mask(text);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		exchange.Dispose();
		return ValueTask.CompletedTask;
	}
}
