// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure;
using Azure.Storage.Blobs;

namespace GoldBull.Workflow.Steps.AzureBlob.Internal;

/// <summary>Tests an <c>azure-storage</c> connection by listing the containers, which signs a call the way the steps do.</summary>
/// <param name="connector">Makes the client of a connection.</param>
/// <param name="options">Say whether an account may be reached without TLS.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>
/// The result holds a reason and no text of the account. Who may use the connection is not checked here: the caller knows the step and looks the
/// connection up for it. A key that may not list containers is reported as not authorized.
/// </remarks>
internal sealed class AzureBlobConnectionTester(AzureBlobConnector connector, IOptionsMonitor<AzureBlobStepOptions> options, TimeProvider clock) : IConnectionTester
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	/// <inheritdoc/>
	public string Type => AzureBlobConnector.TYPE;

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
			AzureBlobAccount account = await connector.OpenAsync(connection, options.CurrentValue.AllowPlaintext, [], timeout.Token).ConfigureAwait(false);
			await foreach (Page<Azure.Storage.Blobs.Models.BlobContainerItem> _ in account.Client.GetBlobContainersAsync(cancellationToken: timeout.Token)
				.AsPages(pageSizeHint: 1).ConfigureAwait(false))
			{
				break;
			}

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
		RequestFailedException { Status: 401 or 403 } => ConnectionFailureReason.Unauthorized,
		RequestFailedException { Status: > 0 } => ConnectionFailureReason.Rejected,
		OperationCanceledException or TimeoutException => ConnectionFailureReason.Timeout,
		// A setting that cannot be used: nothing was sent
		InvalidOperationException => ConnectionFailureReason.RequestRefused,
		// The client gathers the failures of its attempts when the account cannot be reached
		RequestFailedException or AggregateException or HttpRequestException or IOException => ConnectionFailureReason.Unreachable,
		_ => ConnectionFailureReason.Rejected,
	};

	private ConnectionTestResult Result(ConnectionFailureReason reason, long start) => new()
	{
		Succeeded = reason == ConnectionFailureReason.None,
		Latency = clock.GetElapsedTime(start),
		Reason = reason,
	};
}
