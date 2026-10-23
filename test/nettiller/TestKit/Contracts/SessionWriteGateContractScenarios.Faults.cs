// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <content>The scenarios about a gate that cannot decide, and about a gate that is asked after the caller gave up.</content>
public static partial class SessionWriteGateContractScenarios
{
	private static async Task FailureAsync(ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.CanFail, "The harness cannot make the gate fail, so the scenario of the failing gate cannot run.");
		GatedWrite[] allowed = RequireAllowed(harness);

		ISessionWriteGate failing = ContractCheck.NotNull(await harness.CreateGateWithFailingDependencyAsync(cancellationToken), "the gate that the harness created to fail");

		// Every write that the gate would allow is refused while it is failing, whatever the kind of write: a gate that cannot decide has no ground to allow a write, and the session must not read its failure as consent.
		foreach (GatedWrite write in allowed)
		{
			await CheckRefusedWhileFailingAsync(harness, failing, write, cancellationToken);
		}
	}

	private static async Task CheckRefusedWhileFailingAsync(ISessionWriteGateContractHarness harness, ISessionWriteGate failing, GatedWrite write, CancellationToken cancellationToken)
	{
		await using Rig rig = await Rig.OpenAsync(failing, SamplesOf(harness), cancellationToken);

		_ = await ExpectRefusedAsync(rig, write, $"the {write.Kind} write while the gate is failing", cancellationToken);
	}

	// A gate whose decision never comes is held to the time bound that the harness sets: the upload that the gate was asked about is refused when the bound has passed, with the fixed text of every refusal and the reason code of the bound, and
	// nothing is opened for it. The scenario runs the client the way the upload scenario does (the bound is an option of the container, so a session that is built by hand has none), waits until the gate was asked, which is after the
	// timer of the bound is armed, and then advances the clock of the scenario by the bound: no real time passes. A gate that gives up waiting for its dependency and allows the write is the failure that this scenario finds.
	private static async Task HangsAsync(ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.CallBound is not null, "The harness sets no time bound on a call to the gate, so a gate that never answers is not refused at one.");
		TimeSpan bound = harness.Capabilities.CallBound!.Value;
		ISessionWriteGate hanging = ContractCheck.NotNull(await harness.CreateGateWithHangingDependencyAsync(cancellationToken), "the gate that the harness created to hang");

		UploadOutcome outcome = await UploadAsync(hanging, cancellationToken, bound);

		ContractCheck.True(IsRefusal(outcome.Failure), $"The upload was not refused at the bound while the dependency of the gate never answers, but ended with {ContractCheck.Describe(outcome.Failure?.GetType().Name)}: a write that the gate has not judged must not be made.");
		DeviceUnsupportedException refusal = (DeviceUnsupportedException)outcome.Failure!;
		ContractCheck.True(refusal.Message.Contains($"{REASON_CODE_LABEL} {TIMED_OUT_CODE}", StringComparison.Ordinal), $"The refusal of {UPLOAD} at the bound does not name the reason code {TIMED_OUT_CODE}: {ContractCheck.Describe(refusal.Message)}");
		CheckFixedText(refusal, new GatedWrite { Kind = WriteKind.FileTransfer, Text = $"Put {UPLOAD_PATH}" }, $"{UPLOAD} at the bound");
		ContractCheck.Equal(0, outcome.Connections, $"the number of connections that were asked for by {UPLOAD} that was refused at the bound");
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A gate that is asked after cancellation may cancel or fail; neither is an allowance, and only an allowance is judged.")]
	private static async Task CancelledTokenAsync(ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		GatedWrite[] denied = [.. harness.Denied];
		ContractCheck.Requires(denied.Length > 0, "The harness denies no write, so no write can be asked about with a cancelled token.");

		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		foreach (GatedWrite write in denied)
		{
			WriteGateRequest request = new() { Writes = [write], DeviceType = DEVICE_TYPE };
			CommandPolicyDecision? decision = null;

			try
			{
				decision = await ContractCheck.CompletesWithinAsync(harness.Gate.EvaluateAsync(request, cancelled.Token).AsTask(), _bound, $"the gate asked about the {write.Kind} write with a cancelled token", cancellationToken);
			}
			catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException) && !cancellationToken.IsCancellationRequested)
			{
				// The gate cancelled or failed: it did not allow the write.
			}

			ContractCheck.False(decision is { Allowed: true }, $"The gate allowed the {write.Kind} write that it denies when it was asked with a token that was already cancelled.");
		}
	}
}
