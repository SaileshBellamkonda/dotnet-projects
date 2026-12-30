// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>Tests a connection by asking the cluster for its version.</summary>
internal sealed class KubernetesConnectionTester(IConnectionSecrets secrets, IConnectionRedactor redactor, TimeProvider clock) : IConnectionTester
{
	public string Type => KubernetesCluster.TYPE;

	public async ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);
		long start = clock.GetTimestamp();
		try
		{
			using KubernetesCluster cluster = await KubernetesCluster.OpenAsync(connection, secrets, redactor, logger: null, cancellationToken)
				.ConfigureAwait(false);
			(HttpStatusCode status, _) = await cluster.SendAsync(HttpMethod.Get, "version", body: null, contentType: null, cancellationToken).ConfigureAwait(false);
			ConnectionFailureReason reason = (int)status switch
			{
				>= 200 and < 300 => ConnectionFailureReason.None,
				401 or 403 => ConnectionFailureReason.Unauthorized,
				_ => ConnectionFailureReason.Rejected,
			};
			return Result(reason, (int)status, start);
		}
		catch (ConnectionException exception)
		{
			return Result(exception.Reason, exception.StatusCode, start);
		}
		catch (StepFailureException exception)
		{
			// The configuration cannot be used when another attempt would not help, else the cluster was not reached
			bool final = exception.FailureDetails?.IsNonRetriable ?? false;
			return Result(final ? ConnectionFailureReason.RequestRefused : ConnectionFailureReason.Unreachable, status: null, start);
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
