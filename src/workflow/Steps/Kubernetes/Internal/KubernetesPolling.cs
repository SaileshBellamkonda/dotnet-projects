// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>How the workflows read.</summary>
internal static class KubernetesPolling
{
	public static StepCallOptions Reads() =>
		new() { Retry = new StepRetryPolicy(TimeSpan.FromSeconds(5), maxAttempts: 4) { BackoffCoefficient = 2 } };

	// Each read is a call to the cluster and an entry in the history, so what a caller may ask for is bounded
	public static PollOptions Options(TimeSpan? interval, TimeSpan? timeout, TimeSpan usualTimeout)
	{
		TimeSpan first = interval ?? TimeSpan.FromSeconds(5);
		first = first < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : first;
		TimeSpan cap = TimeSpan.FromSeconds(30);
		return new PollOptions
		{
			Interval = first,
			MaxInterval = cap < first ? first : cap,
			Backoff = 1.5,
			Timeout = timeout ?? usualTimeout,
			MaxAttempts = 1000,
		};
	}
}
