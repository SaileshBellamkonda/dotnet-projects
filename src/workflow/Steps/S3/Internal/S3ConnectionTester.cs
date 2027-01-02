// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Amazon.S3;

namespace GoldBull.Workflow.Steps.S3.Internal;

/// <summary>Tests an <c>s3</c> connection by listing the buckets, which signs a call the way the steps do.</summary>
/// <param name="secrets">Reads the settings of a connection.</param>
/// <param name="options">Say whether a store may be reached without TLS.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>
/// The result holds a reason and no text of the store. Who may use the connection is not checked here: the caller knows the step and looks the
/// connection up for it. A key that may not list buckets is reported as not authorized.
/// </remarks>
internal sealed class S3ConnectionTester(IConnectionSecrets secrets, IOptionsMonitor<S3StepOptions> options, TimeProvider clock) : IConnectionTester
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	/// <inheritdoc/>
	public string Type => S3Connector.TYPE;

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
			using AmazonS3Client client = await S3Connector.OpenAsync(
				secrets, connection, options.CurrentValue.AllowPlaintext, [], timeout.Token).ConfigureAwait(false);
			_ = await client.ListBucketsAsync(timeout.Token).ConfigureAwait(false);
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
		AmazonS3Exception { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => ConnectionFailureReason.Unauthorized,
		OperationCanceledException or TimeoutException => ConnectionFailureReason.Timeout,
		// A setting that cannot be used: nothing was sent
		InvalidOperationException => ConnectionFailureReason.RequestRefused,
		_ when exception is HttpRequestException or IOException || exception.InnerException is HttpRequestException or IOException
			=> ConnectionFailureReason.Unreachable,
		_ => ConnectionFailureReason.Rejected,
	};

	private ConnectionTestResult Result(ConnectionFailureReason reason, long start) => new()
	{
		Succeeded = reason == ConnectionFailureReason.None,
		Latency = clock.GetElapsedTime(start),
		Reason = reason,
	};
}
