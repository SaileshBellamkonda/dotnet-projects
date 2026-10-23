// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <content>The scenario about attempts that overlap: calls to different devices that are all inside their connect at the same moment.</content>
public static partial class ConnectionGuardContractScenarios
{
	private static async Task ConcurrentAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		RequireStatePerDevice(harness);
		string[] devices = [.. Enumerable.Range(1, DEVICES).Select(static number => NewDevice($"concurrent-{number}"))];
		ConnectionGuardContractProbe probe = new(harness.Guard);
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe]);

		(CommandResult? Result, Exception? Failure)[] ended = await HoldTogetherAsync(
			rig,
			probe,
			devices,
			() =>
			{
				ContractCheck.Equal(devices.Length, probe.Attempts.Count, "the number of times the guard was asked while every call was inside its connect");
				ContractCheck.True(probe.Decisions.All(static decision => decision?.Allowed == true), "the guard refused an attempt for a device that it has no history with while attempts for other devices were in flight.");
				ContractCheck.Equal(0, probe.Outcomes.Count, "the number of outcomes the guard was told while every attempt was in flight");
				return Task.CompletedTask;
			},
			cancellationToken);

		ExpectGuardBehaved(probe);
		for (int index = 0; index < ended.Length; index++)
		{
			ContractCheck.True(ended[index].Failure is null, $"the call to device {index + 1} of {devices.Length} ended with {NameOf(ended[index].Failure)} after the attempts were let go.");
		}

		IReadOnlyList<(ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome)> outcomes = probe.Outcomes;
		ContractCheck.Equal(devices.Length, outcomes.Count, "the number of outcomes the guard was told for attempts that were in flight together");
		foreach (ConnectionAttempt attempt in probe.Attempts)
		{
			(ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome)[] own = [.. outcomes.Where(pair => ReferenceEquals(pair.Attempt, attempt))];
			ContractCheck.Equal(1, own.Length, "the number of outcomes the guard was told for one of the attempts");
			ContractCheck.Equal(ConnectionAttemptResult.Connected, own[0].Outcome.Result, "how the guard was told that an attempt that was in flight with others ended");
		}

		if (!harness.Capabilities.CanBeDrivenToRefusal)
		{
			return;
		}

		string refused = NewDevice("concurrent-refused");
		string[] others = [.. Enumerable.Range(1, DEVICES - 1).Select(static number => NewDevice($"concurrent-other-{number}"))];
		ConnectionGuardContractProbe second = new(harness.Guard);
		await using ConnectionGuardContractRig rigOfRefusal = ConnectionGuardContractRig.Create(harness.Clock, [second]);
		await DriveAsync(harness, rigOfRefusal, refused, cancellationToken);
		second.Clear();

		(CommandResult? Result, Exception? Failure)[] connected = await HoldTogetherAsync(
			rigOfRefusal,
			second,
			others,
			async () =>
			{
				(CommandResult? _, Exception? refusal) = await CallAsync(rigOfRefusal, refused, cancellationToken);
				ExpectGuardBehaved(second);
				ContractCheck.True(refusal is not null, "the call to the device that the guard was driven to refuse was not refused while the attempts at other devices were in flight.");
			},
			cancellationToken);

		ExpectGuardBehaved(second);
		for (int index = 0; index < connected.Length; index++)
		{
			ContractCheck.True(connected[index].Failure is null, $"the call to device {index + 1} of {others.Length} ended with {NameOf(connected[index].Failure)} while the guard refused another device.");
		}
	}

	// Starts a call to each device and holds the connect of each until all the calls are inside it (a connect to another device is not held), so that all the attempts are in flight at the same moment, runs what the
	// scenario checks while they are, and lets them go. The calls meet at a handshake and not at a delay, so the order in which they start does not matter. A call that ends before the others are in, a refusal for a device
	// that has to be allowed, is reported at once and not after the bound.
	private static async Task<(CommandResult? Result, Exception? Failure)[]> HoldTogetherAsync(
		ConnectionGuardContractRig rig,
		ConnectionGuardContractProbe probe,
		string[] devices,
		Func<Task> whileHeld,
		CancellationToken cancellationToken)
	{
		int arrived = 0;
		HashSet<string> held = [.. devices];
		TaskCompletionSource allIn = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		rig.Transports.Hold = async (request, token) =>
		{
			if (!held.Contains(request.Host))
			{
				return;
			}

			if (Interlocked.Increment(ref arrived) == devices.Length)
			{
				_ = allIn.TrySetResult();
			}

			await release.Task.WaitAsync(token).ConfigureAwait(false);
		};

		Task<(CommandResult? Result, Exception? Failure)>[] calls = [.. devices.Select(device => rig.CallAsync(device, cancellationToken))];
		try
		{
			Task first = await ContractCheck.CompletesWithinAsync(Task.WhenAny(allIn.Task, Task.WhenAny(calls)), _bound, "the calls reaching their connect together", cancellationToken);
			if (!ReferenceEquals(first, allIn.Task))
			{
				int index = Array.FindIndex(calls, static call => call.IsCompleted);
				(CommandResult? _, Exception? failure) = await calls[index];
				ExpectGuardBehaved(probe);
				throw ContractCheck.Fail($"the call to device {index + 1} of {devices.Length} ended with {NameOf(failure)} while the attempts at other devices were in flight: a guard judges each device on its own.");
			}

			await whileHeld();
		}
		finally
		{
			_ = release.TrySetResult();
		}

		(CommandResult? Result, Exception? Failure)[] ended = await ContractCheck.CompletesWithinAsync(Task.WhenAll(calls), _bound, "the calls that were let go", cancellationToken);
		rig.Transports.Hold = null;
		return ended;
	}
}
