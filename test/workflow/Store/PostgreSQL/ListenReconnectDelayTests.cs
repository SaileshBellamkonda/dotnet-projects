// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves <see cref="PostgreSqlWorkflowStore.ComputeListenReconnectDelay"/>'s jitter bounds directly, without
/// racing a real reconnect against a container — mirroring <c>Engine.LoopBackoffTests</c>' own precedent of
/// testing a pure delay computation in isolation from any actual timer.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ListenReconnectDelayTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ComputeListenReconnectDelay_EverySample_FallsWithinTheBaseToBasePlusJitterRange()
	{
		for (int i = 0; i < 100; i++)
		{
			TimeSpan delay = PostgreSqlWorkflowStore.ComputeListenReconnectDelay();

			Assert.True(delay >= TimeSpan.FromSeconds(5), $"Expected at least the 5-second base delay, got {delay}.");
			Assert.True(delay < TimeSpan.FromSeconds(7), $"Expected less than the 5-second base plus 2-second max jitter, got {delay}.");
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ComputeListenReconnectDelay_RepeatedCalls_AreNotAllIdentical()
	{
		// The guard the jitter test needs: a fixed, non-randomized delay would pass the bounds check above forever
		// without actually avoiding a synchronized reconnect storm.
		HashSet<TimeSpan> distinctDelays = [.. Enumerable.Range(0, 20).Select(_ => PostgreSqlWorkflowStore.ComputeListenReconnectDelay())];

		Assert.True(distinctDelays.Count > 1, "Expected repeated calls to produce varying delays, proving jitter is actually applied.");
	}
}
