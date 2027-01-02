// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using Azure.Messaging.ServiceBus;

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>Tests a <c>servicebus</c> connection by opening a link to the service, without sending a message.</summary>
/// <param name="connector">Opens the link.</param>
/// <param name="options">The unkeyed options, which say whether plain text is allowed: there is one tester for every service key.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>
/// The result holds a reason and no text of the service. A connection string with an <c>EntityPath</c> is tested against that queue or topic;
/// any other connection against a queue name that does not exist, so a credential whose rights are limited to one queue is reported as
/// unauthorized. Who may use the connection is not checked here: the caller knows the step and looks the connection up for it.
/// </remarks>
internal sealed class ServiceBusConnectionTester(
	ServiceBusConnector connector, IOptionsMonitor<ServiceBusStepOptions> options, TimeProvider clock) : IConnectionTester
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	/// <inheritdoc/>
	public string Type => ServiceBusConnector.TYPE;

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
			IServiceBusLink link = await connector.OpenAsync(connection, options.CurrentValue.AllowPlaintext, [], timeout.Token).ConfigureAwait(false);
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
		UnauthorizedAccessException => ConnectionFailureReason.Unauthorized,
		ServiceBusException { Reason: ServiceBusFailureReason.ServiceCommunicationProblem } or SocketException or IOException =>
			ConnectionFailureReason.Unreachable,
		ServiceBusException { Reason: ServiceBusFailureReason.ServiceTimeout } or OperationCanceledException or TimeoutException =>
			ConnectionFailureReason.Timeout,
		// A setting that cannot be used: nothing was permitted to be sent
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
