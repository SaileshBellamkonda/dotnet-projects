// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <content>The scenario about sessions that ask one gate at the same time.</content>
public static partial class SessionWriteGateContractScenarios
{
	private const int WIDE_WAVE_SESSIONS = 8;

	private static async Task ConcurrentAsync(ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		RequireStatelessGate(harness);
		GatedWrite allowed = RequireAllowed(harness)[0];
		GatedWrite denied = RequireDenied(harness)[0];

		// A pair first: one session asks for a write that the gate denies and one for a write that it allows, held until both have asked and then let go together, so that a gate that lets the answer for one call
		// leak into the other is caught in every order of arrival. Then a wide wave of the same, for a gate that is thread-safe by luck.
		await RunWaveAsync(harness, allowed, denied, 1, cancellationToken);
		await RunWaveAsync(harness, allowed, denied, WIDE_WAVE_SESSIONS / 2, cancellationToken);
	}

	// Brings sessions together at the gate: each of them asks for its write, the gate in front of the gate under test holds the first question of every session until all have asked, and the calls are judged when they
	// have all ended. The wait for them is bounded only to end a wave in which a session never asks or a gate hangs, with a message instead of a hang.
	private static async Task RunWaveAsync(ISessionWriteGateContractHarness harness, GatedWrite allowed, GatedWrite denied, int pairs, CancellationToken cancellationToken)
	{
		ParkingGate parking = new(harness.Gate, pairs * 2);
		List<Rig> rigs = [];

		// The calls run with a token of their own that is cancelled when the wave ends, so that a call that is still waiting on a gate that hangs is freed before its session is disposed.
		using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		try
		{
			List<(Rig Rig, GatedWrite Write, bool IsAllowed)> sessions = [];
			for (int pair = 0; pair < pairs; pair++)
			{
				sessions.Add((await OpenAsync(rigs, parking, harness, cancellationToken), denied, false));
				sessions.Add((await OpenAsync(rigs, parking, harness, cancellationToken), allowed, true));
			}

			List<Task<string>> calls = [.. sessions.Select(session => DriveAsync(session.Rig, session.Write, abandon.Token))];

			await ContractCheck.CompletesWithinAsync(Task.WhenAll(calls.Select(SettleAsync)), _bound, "the sessions that ask the gate at the same time", cancellationToken);

			for (int index = 0; index < sessions.Count; index++)
			{
				(Rig rig, GatedWrite write, bool isAllowed) = sessions[index];
				string other = isAllowed ? "denies" : "allows";
				string subject = $"{Subject(write, isAllowed ? "allows" : "denies")}, asked while another session asked for a write that it {other}";

				if (isAllowed)
				{
					await ContractCheck.DoesNotThrowAsync(() => calls[index], subject);
					continue;
				}

				DeviceUnsupportedException refusal = await ContractCheck.ThrowsAsync<DeviceUnsupportedException>(() => calls[index], subject);
				ContractCheck.Equal(rig.WritesAfterOpen, rig.Transport.Writes.Count, $"the number of writes sent to the device for {subject}");
				CheckFixedText(refusal, write, subject);
			}
		}
		finally
		{
			await abandon.CancelAsync();
			parking.Release();
			foreach (Rig rig in rigs)
			{
				await rig.DisposeAsync();
			}
		}
	}

	private static async Task<Rig> OpenAsync(List<Rig> rigs, ISessionWriteGate gate, ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		Rig rig = await Rig.OpenAsync(gate, SamplesOf(harness), cancellationToken);
		rigs.Add(rig);
		return rig;
	}
}
