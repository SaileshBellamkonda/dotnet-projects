// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <content>The scenario about the connection that carries the bytes of a file transfer, which is an attempt of its own.</content>
public static partial class ConnectionGuardContractScenarios
{
	private static async Task FileChannelAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		string device = NewDevice("file-channel");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		ConnectionGuardContractStub later = new();
		later.Decide(static (attempt, _) => ValueTask.FromResult(attempt.Purpose == ConnectionPurpose.FileChannel ? ConnectionGuardDecision.Deny(FILE_CHANNEL_CODE) : ConnectionGuardDecision.Allow()));
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(
			harness.Clock,
			[probe, later],
			static options =>
			{
				options.DeviceType = "cisco_ios";
				options.MaxConcurrentSessionsPerDevice = 2;
			});
		byte[] content = [1, 2, 3];
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = "flash:/contract.bin", Content = content };

		Exception refusal = await ContractCheck.ThrowsAnyWithinAsync(() => rig.Client.TransferFileAsync(new DeviceTarget(device), request, cancellationToken), _bound, "the transfer whose file channel a later guard refuses", cancellationToken);

		ExpectGuardBehaved(probe);
		IReadOnlyList<ConnectionAttempt> attempts = probe.Attempts;
		ContractCheck.Equal(2, attempts.Count, "the number of times the guard was asked about a transfer that needs a connection for its bytes");
		ContractCheck.True(
			probe.Decisions.Count == 2 && probe.Decisions[1]?.Allowed == true,
			"the guard refused the attempt for the file channel of the transfer, but it has no history with the device and has to allow it.");
		ContractCheck.Equal(ConnectionPurpose.Session, attempts[0].Purpose, "the purpose of the first attempt of a transfer");
		ContractCheck.Equal(ConnectionPurpose.FileChannel, attempts[1].Purpose, "the purpose of the second attempt of a transfer");
		foreach (ConnectionAttempt attempt in attempts)
		{
			ContractCheck.Equal(DeviceOperationKind.TransferFile, attempt.Operation.Kind, "the kind of call that an attempt of a transfer is for");
			ContractCheck.Equal(1, attempt.Number, "the number of an attempt of a transfer");
			ContractCheck.Equal(1, attempt.MaxAttempts, "the most attempts of a connect of a transfer");
			ContractCheck.Equal(device, attempt.Operation.Host, "the host of an attempt of a transfer");
		}

		ContractCheck.True(
			string.Equals(attempts[0].CredentialFingerprint, attempts[1].CredentialFingerprint, StringComparison.Ordinal),
			"the two connections of one transfer carried different fingerprints of the credentials.");
		ContractCheck.True(refusal is DeviceBusyException busy && busy.Message.Contains(FILE_CHANNEL_CODE, StringComparison.Ordinal), $"the transfer ended with {NameOf(refusal)}, but it had to end with the refusal of the later guard.");

		IReadOnlyList<(ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome)> outcomes = probe.Outcomes;
		ContractCheck.Equal(2, outcomes.Count, "the number of outcomes the guard was told for a transfer whose file channel was refused");
		ContractCheck.True(ReferenceEquals(attempts[0], outcomes[0].Attempt), "the first outcome was told for another attempt than the shell.");
		ContractCheck.Equal(ConnectionAttemptResult.Connected, outcomes[0].Outcome.Result, "how the guard was told that the shell of the transfer ended");
		ContractCheck.True(ReferenceEquals(attempts[1], outcomes[1].Attempt), "the second outcome was told for another attempt than the file channel.");
		ContractCheck.Equal(ConnectionAttemptResult.NotAttempted, outcomes[1].Outcome.Result, "how the guard was told that the file channel that a later guard refused ended");

		ContractCheck.Equal(1, rig.Transports.Requests.Count, "the number of connects made for a transfer whose file channel was refused");
		ContractCheck.True(rig.Transports.Transports.All(static transport => transport.Disposed), "the shell that was opened for a transfer whose file channel was refused was left open.");
		ExpectLeaseReleased(rig, 1, "the transfer whose file channel was refused");
	}
}
