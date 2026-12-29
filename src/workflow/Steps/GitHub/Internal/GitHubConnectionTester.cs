// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>Tests a GitHub connection by reading the rate limits of the token, which every kind of token may and which costs no call.</summary>
/// <param name="clients">Gives the client of the connection.</param>
/// <param name="clock">Measures how long the test takes.</param>
/// <remarks>The setting <c>TestPath</c> names another path, for a connection whose limits leave out <c>rate_limit</c>.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class GitHubConnectionTester(IConnectionHttpClientProvider clients, TimeProvider clock) : IConnectionTester
{
	// The connection type is guarded, so the client is asked for under the step that runs the testers
	private const string TEST_STEP = "Connections/Test";

	private const string TEST_PATH = "rate_limit";

	/// <inheritdoc />
	public string Type => GitHubConnectionType.NAME;

	/// <inheritdoc />
	public async ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);

		long start = clock.GetTimestamp();
		try
		{
			HttpClient client = await clients.GetClientAsync(connection.Name, TEST_STEP, cancellationToken).ConfigureAwait(false);
			Uri address = ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, connection.GetOptional("TestPath") ?? TEST_PATH);
			using HttpRequestMessage request = new(HttpMethod.Get, address);
			GitHubRequestHeaders.Add(request, connection);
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
		catch (Exception exception) when (exception is HttpRequestException or IOException)
		{
			return Result(ConnectionFailureReason.Unreachable, status: null, start);
		}
		catch (Exception exception) when (exception is TimeoutException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			return Result(ConnectionFailureReason.Timeout, status: null, start);
		}
		catch (InvalidOperationException)
		{
			// A setting that cannot be used, such as a version that is no date: nothing was sent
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
