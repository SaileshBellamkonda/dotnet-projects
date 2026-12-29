// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>Tests a GitLab connection by reading the user of the token, which a token with the scope <c>read_user</c>, <c>read_api</c> or <c>api</c> may.</summary>
/// <param name="clients">Gives the client of the connection.</param>
/// <param name="clock">Measures how long the test takes.</param>
/// <remarks>The setting <c>TestPath</c> names another path, for a connection whose limits leave out <c>user</c> or a token without one of these scopes.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class GitLabConnectionTester(IConnectionHttpClientProvider clients, TimeProvider clock) : IConnectionTester
{
	// The connection type is guarded, so the client is asked for under the step that runs the testers
	private const string TEST_STEP = "Connections/Test";

	private const string TEST_PATH = "user";

	/// <inheritdoc />
	public string Type => GitLabConnectionType.NAME;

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
			GitLabRequestHeaders.Add(request);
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
			// A setting that cannot be used, such as a header name of the key that is none: nothing was sent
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
