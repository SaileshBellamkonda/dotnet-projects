// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Connections.Internal;

/// <summary>Runs the steps of <see cref="IConnectionSteps"/>.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="testers">The testers of the connection types; of two for one type, the one registered last is used.</param>
internal sealed class ConnectionSteps(IConnectionSource source, IEnumerable<IConnectionTester> testers) : IConnectionSteps
{
	// What AddConnectionSteps registers the step as, without a service key, and so what a connection is asked to admit.
	private const string TEST_STEP = "Connections/Test";

	/// <inheritdoc />
	public async Task<ConnectionTestResult> TestV1Async(string connectionName, CancellationToken cancellationToken = default)
	{
		try
		{
			// The testers check no step, so the connection is read for this one first.
			ConnectionDefinition connection = await source.GetForStepAsync(connectionName, TEST_STEP, cancellationToken).ConfigureAwait(false);
			IConnectionTester? tester = testers.LastOrDefault(candidate => string.Equals(candidate.Type, connection.Type, StringComparison.OrdinalIgnoreCase));
			return tester is null
				? Failed(ConnectionFailureReason.NoTester)
				: await TestAsync(tester, connection, cancellationToken).ConfigureAwait(false);
		}
		catch (ConnectionException exception)
		{
			// A result, not a failed step: nothing then retries against a service that just refused.
			return Failed(exception.Reason, exception.StatusCode);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Replaced by an exception that quotes nothing; a failed step keeps its message.")]
	private static async Task<ConnectionTestResult> TestAsync(IConnectionTester tester, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		try
		{
			return await tester.TestAsync(connection, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not (ConnectionException or OutOfMemoryException or StackOverflowException)
			&& !(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
		{
			// What a tester throws may quote the service or a secret, and the message of a failed step is kept in the
			// history, so only the type of the exception goes on.
			throw new InvalidOperationException($"The tester of the connection '{connection.Name}' failed with {exception.GetType().Name}.");
		}
	}

	private static ConnectionTestResult Failed(ConnectionFailureReason reason, int? status = null)
		=> new() { Succeeded = false, StatusClass = status / 100, Latency = TimeSpan.Zero, Reason = reason };
}
