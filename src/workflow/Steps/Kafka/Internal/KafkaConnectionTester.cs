// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Confluent.Kafka;

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>Tests a <c>kafka</c> connection by asking the cluster for its metadata, without producing a record.</summary>
/// <param name="connector">Opens the link.</param>
/// <param name="options">The unkeyed options, which say whether plain text is allowed: there is one tester for every service key.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>
/// The result holds a reason and no text of the cluster. Whether an account may produce to a topic is not checked. Who may use the connection
/// is not checked here: the caller knows the step and looks the connection up for it.
/// </remarks>
internal sealed class KafkaConnectionTester(KafkaConnector connector, IOptionsMonitor<KafkaStepOptions> options, TimeProvider clock) : IConnectionTester
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	/// <inheritdoc/>
	public string Type => KafkaConnector.TYPE;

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
			IKafkaLink link = await connector.OpenAsync(connection, options.CurrentValue.AllowPlaintext, [], timeout.Token).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable disposal = link.ConfigureAwait(false);
			await link.ProbeAsync(timeout.Token).ConfigureAwait(false);
			return Result(ConnectionFailureReason.None, start);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			return Result(ReasonOf(exception), start);
		}
	}

	private static ConnectionFailureReason ReasonOf(Exception exception) => exception switch
	{
		ConnectionException failure => failure.Reason,
		KafkaException kafka => KafkaFailure.KindOf(kafka.Error.Code),
		OperationCanceledException or TimeoutException => ConnectionFailureReason.Timeout,
		// A setting that cannot be used: nothing was sent
		InvalidOperationException or NotSupportedException or ArgumentException => ConnectionFailureReason.RequestRefused,
		_ => ConnectionFailureReason.Rejected,
	};

	private ConnectionTestResult Result(ConnectionFailureReason reason, long start) => new()
	{
		Succeeded = reason == ConnectionFailureReason.None,
		Latency = clock.GetElapsedTime(start),
		Reason = reason,
	};
}
