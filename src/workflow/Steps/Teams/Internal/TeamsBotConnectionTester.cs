// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Tests a bot connection by getting an access token with its client credentials, which posts nothing.</summary>
/// <param name="tokens">Gets the access token of the connection.</param>
/// <param name="clock">Measures how long the test takes.</param>
internal sealed class TeamsBotConnectionTester(IConnectionAccessTokenProvider tokens, TimeProvider clock) : IConnectionTester
{
	/// <inheritdoc />
	public string Type => TeamsConnectionTypes.BOT;

	/// <inheritdoc />
	public async ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);

		long start = clock.GetTimestamp();
		try
		{
			_ = await tokens.GetAsync(connection, rejectedToken: null, cancellationToken).ConfigureAwait(false);
			return Result(ConnectionFailureReason.None, status: null, start);
		}
		catch (ConnectionException exception)
		{
			return Result(exception.Reason, exception.StatusCode, start);
		}
		catch (Exception exception) when (exception is TimeoutException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			return Result(ConnectionFailureReason.Timeout, status: null, start);
		}
		catch (InvalidOperationException)
		{
			// The connection does not sign in with client credentials, or a setting of it cannot be used
			return Result(ConnectionFailureReason.RequestRefused, status: null, start);
		}
	}

	private ConnectionTestResult Result(ConnectionFailureReason reason, int? status, long start) => new()
	{
		Succeeded = reason == ConnectionFailureReason.None,
		StatusClass = status / 100,
		Latency = clock.GetElapsedTime(start),
		Reason = reason,
	};
}
