// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections.Pipeline;

namespace GoldBull.Connections;

/// <summary>Tests an <c>http</c> connection with one <c>GET</c> of its <c>TestPath</c>, through the client that the steps use.</summary>
/// <param name="clients">Builds the client of the connection.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>
/// <para>
/// The request is sent once and the body of the answer is not read. Who may use the connection is not checked here: the caller knows the step and looks
/// the connection up for it.
/// </para>
/// </remarks>
internal sealed class HttpConnectionTester(ConnectionHttpClientProvider clients, TimeProvider clock) : IConnectionTester
{
	/// <inheritdoc />
	public string Type => "http";

	/// <inheritdoc />
	public async ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);

		long start = clock.GetTimestamp();
		try
		{
			HttpClient client = await clients.GetClientAsync(connection, cancellationToken).ConfigureAwait(false);
			Uri address = ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, connection.GetOptional("TestPath") ?? string.Empty);
			using HttpRequestMessage request = new(HttpMethod.Get, address);
			request.Options.Set(ConnectionRequestOptions.RetryMode, ConnectionRetryMode.Never);
			request.Options.Set(ConnectionRequestOptions.Streaming, true);
			using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
				.ConfigureAwait(false);
			return Answered((int)response.StatusCode, start);
		}
		catch (ConnectionException exception)
		{
			// A body that is announced as too large is not read either, so what the service answered counts
			return exception.Reason == ConnectionFailureReason.ResponseTooLarge && exception.StatusCode is { } status
				? Answered(status, start)
				: Result(exception.Reason, exception.StatusCode, start);
		}
		catch (HttpRequestException)
		{
			return Result(ConnectionFailureReason.Unreachable, status: null, start);
		}
		catch (Exception exception) when (exception is TimeoutException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			return Result(ConnectionFailureReason.Timeout, status: null, start);
		}
		catch (InvalidOperationException)
		{
			// A setting that cannot be used, such as an address that is none: nothing was permitted to be sent
			return Result(ConnectionFailureReason.RequestRefused, status: null, start);
		}
	}

	private ConnectionTestResult Answered(int status, long start)
	{
		ConnectionFailureReason reason = status switch
		{
			>= 200 and < 300 => ConnectionFailureReason.None,
			401 or 403 => ConnectionFailureReason.Unauthorized,
			_ => ConnectionFailureReason.Rejected,
		};
		return Result(reason, status, start);
	}

	private ConnectionTestResult Result(ConnectionFailureReason reason, int? status, long start) => new()
	{
		Succeeded = reason == ConnectionFailureReason.None,
		StatusClass = status / 100,
		Latency = clock.GetElapsedTime(start),
		Reason = reason,
	};
}
