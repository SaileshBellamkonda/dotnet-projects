// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>Tests a Slack connection by asking Slack who the token belongs to.</summary>
/// <param name="clients">Gives the client of the connection.</param>
/// <param name="clock">Measures how long the test takes.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class SlackConnectionTester(IConnectionHttpClientProvider clients, TimeProvider clock) : IConnectionTester
{
	// The connection type is guarded, so the client is asked for under the step that runs the testers
	private const string TEST_STEP = "Connections/Test";

	/// <inheritdoc />
	public string Type => SlackConnectionType.NAME;

	/// <inheritdoc />
	public async ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);

		long start = clock.GetTimestamp();
		try
		{
			HttpClient client = await clients.GetClientAsync(connection.Name, TEST_STEP, cancellationToken).ConfigureAwait(false);
			Uri address = ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, "auth.test");
			using HttpRequestMessage request = new(HttpMethod.Post, address);
			request.Options.Set(ConnectionRequestOptions.RetryMode, ConnectionRetryMode.Never);
			using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
			byte[] answer = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			int status = (int)response.StatusCode;
			return Result(ReasonOf(status, SlackAnswer.Read(answer, SlackJsonContext.Default.SlackReply)), status, start);
		}
		catch (ConnectionException exception)
		{
			return Result(exception.Reason, exception.StatusCode, start);
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException)
		{
			return Result(ConnectionFailureReason.Unreachable, status: null, start);
		}
		catch (Exception exception) when (exception is TimeoutException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			return Result(ConnectionFailureReason.Timeout, status: null, start);
		}
		catch (InvalidOperationException)
		{
			// A setting that cannot be used, such as an address that is none: nothing was sent
			return Result(ConnectionFailureReason.RequestRefused, status: null, start);
		}
	}

	// Slack refuses a token with status 200, so the error code decides.
	private static ConnectionFailureReason ReasonOf(int status, SlackReply? reply)
	{
		if (status is >= 200 and < 300 && reply is { Ok: true })
		{
			return ConnectionFailureReason.None;
		}

		return status is 401 or 403 || reply?.Error is "invalid_auth" or "not_authed" or "account_inactive" or "token_revoked" or "token_expired"
			or "missing_scope" or "no_permission"
			? ConnectionFailureReason.Unauthorized
			: ConnectionFailureReason.Rejected;
	}

	private ConnectionTestResult Result(ConnectionFailureReason reason, int? status, long start) => new()
	{
		Succeeded = reason == ConnectionFailureReason.None,
		StatusClass = status / 100,
		Latency = clock.GetElapsedTime(start),
		Reason = reason,
	};
}
