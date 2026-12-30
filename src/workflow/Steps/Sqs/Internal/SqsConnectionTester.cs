// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>Tests an <c>sqs</c> connection by asking the service for one of its queues, without sending a message.</summary>
/// <param name="connector">Makes the client.</param>
/// <param name="options">The unkeyed options, which say whether plain text is allowed: there is one tester for every service key.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>
/// The result holds a reason and no text of the service. A key that may not list queues is reported as not authorized. Whether it may send to a
/// queue is not checked. Who may use the connection is not checked here: the caller knows the step and looks the connection up for it.
/// </remarks>
internal sealed class SqsConnectionTester(SqsConnector connector, IOptionsMonitor<SqsStepOptions> options, TimeProvider clock) : IConnectionTester
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	/// <inheritdoc/>
	public string Type => SqsConnector.TYPE;

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What a failure says can quote a secret, so only its kind goes on.")]
	public async ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);

		long start = clock.GetTimestamp();
		try
		{
			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeout.CancelAfter(_timeout);
			using ISqsLink link = await connector.OpenAsync(connection, options.CurrentValue.AllowPlaintext, [], timeout.Token).ConfigureAwait(false);
			await link.ProbeAsync(timeout.Token).ConfigureAwait(false);
			return Result(ConnectionFailureReason.None, start);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			return Result(SqsFailure.KindOf(exception), start);
		}
	}

	private ConnectionTestResult Result(ConnectionFailureReason reason, long start) => new()
	{
		Succeeded = reason == ConnectionFailureReason.None,
		Latency = clock.GetElapsedTime(start),
		Reason = reason,
	};
}
