// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T2, lab rows (one device): the host keys of a real OpenSSH server are replaced between two runs of a client that pinned the old key. The client must refuse the new key (and say which key it
/// was shown), accept it once it is pinned, and a replaced key of a type the client never negotiated must not matter. The server is a container of this class alone (<see cref="SshLabFixture"/>), and every
/// test puts its keys back.
/// </summary>
/// <param name="fixture">The lab server of this class.</param>
[Trait("Category", "Docker")]
[Collection(SshLabCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostKeyRotationTests(SshLabFixture fixture) : IClassFixture<SshLabFixture>
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	/// <summary>
	/// Verifies a full rotation (all three host keys replaced, <c>sshd</c> reloaded): the client that pinned the old key is refused by the probe and by a command with the fingerprint of the NEW key (the one
	/// <c>ssh-keygen</c> reads from the new key file), the refusal does not depend on the credentials being right, and a client that pins the new key works again.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RotatedHostKeys_AreRefusedWithTheNewFingerprintUntilTheNewKeyIsPinned()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		string original = lab.Target.HostKeyFingerprintSha256;

		try
		{
			using LabClient oldPin = LabClient.Create(lab.Target);
			DeviceProbeResult control = await oldPin.Client.TestConnectionAsync(oldPin.Target, testToken);

			// Act
			await lab.RotateHostKeysAsync(cancellationToken: testToken);
			string rotated = await lab.ReadHostKeyFingerprintAsync("ecdsa", testToken);
			DeviceProbeResult refusedProbe = await oldPin.Client.TestConnectionAsync(oldPin.Target, testToken);
			DeviceHostKeyException refusedCommand = await Assert.ThrowsAsync<DeviceHostKeyException>(() => oldPin.Client.SendCommandAsync(oldPin.Target, "uname", cancellationToken: testToken));
			using LabClient newPin = LabClient.Create(lab.Target, configureSsh: ssh => ssh.HostKeyFingerprints[lab.Target.PinKey] = rotated);
			DeviceProbeResult acceptedProbe = await newPin.Client.TestConnectionAsync(newPin.Target, testToken);
			CommandResult accepted = await newPin.Client.SendCommandAsync(newPin.Target, "uname", cancellationToken: testToken);

			// Assert
			Assert.True(control.Connected, control.Error);
			Assert.Equal(original, control.HostKeyFingerprintSha256);
			Assert.NotEqual(original, rotated);
			Assert.False(refusedProbe.Connected);
			Assert.Equal(nameof(DeviceHostKeyException), refusedProbe.ErrorKind);
			Assert.Equal(rotated, refusedProbe.HostKeyFingerprintSha256);
			Assert.Equal("ecdsa-sha2-nistp256", refusedProbe.HostKeyName);
			Assert.Equal(rotated, refusedCommand.PresentedFingerprintSha256);
			Assert.Equal("ecdsa-sha2-nistp256", refusedCommand.HostKeyName);
			Assert.Contains($"SHA256:{rotated}", refusedCommand.Message, StringComparison.Ordinal);
			Assert.Contains($"SHA256:{original}", refusedCommand.Message, StringComparison.Ordinal);
			Assert.True(acceptedProbe.Connected, acceptedProbe.Error);
			Assert.Equal(rotated, acceptedProbe.HostKeyFingerprintSha256);
			Assert.Equal("Linux", accepted.Output.Trim());
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies that the refusal does not consume the credentials: a rotated key is rejected before authentication, so the server logs a connection that closed before login and no failed password, and
	/// that restoring the original keys makes the original pin work again with no change on the client.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RotatedHostKeys_AreRefusedBeforeAnyCredentialIsSent_AndTheOriginalPinWorksAgainAfterTheKeysAreRestored()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			using LabClient oldPin = LabClient.Create(lab.Target);
			int failedBefore = await lab.CountLogAsync("Failed password|Accepted password", testToken);

			// Act
			await lab.RotateHostKeysAsync(cancellationToken: testToken);
			DeviceProbeResult refused = await oldPin.Client.TestConnectionAsync(oldPin.Target, testToken);
			await lab.SyncLogAsync(testToken);
			int failedAfter = await lab.CountLogAsync("Failed password|Accepted password", testToken);
			await lab.RestoreAsync(testToken);
			DeviceProbeResult restored = await oldPin.Client.TestConnectionAsync(oldPin.Target, testToken);

			// Assert
			Assert.False(refused.Connected);
			Assert.Equal(nameof(DeviceHostKeyException), refused.ErrorKind);

			// No password was tried and none accepted: the refusal came before authentication.
			Assert.Equal(failedBefore, failedAfter);
			Assert.True(restored.Connected, restored.Error);
			Assert.Equal(lab.Target.HostKeyFingerprintSha256, restored.HostKeyFingerprintSha256);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies that replacing only the RSA and Ed25519 host keys leaves a client that pinned the ECDSA key undisturbed: the pin is the key the server presents, and the client negotiates ECDSA first.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RotatingOnlyOtherKeyTypes_LeavesThePinnedEcdsaKeyValid()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			string rsaBefore = await lab.ReadHostKeyFingerprintAsync("rsa", testToken);
			using LabClient pinned = LabClient.Create(lab.Target);

			// Act
			await lab.RotateHostKeysAsync(["rsa", "ed25519"], testToken);
			string rsaAfter = await lab.ReadHostKeyFingerprintAsync("rsa", testToken);
			DeviceProbeResult probe = await pinned.Client.TestConnectionAsync(pinned.Target, testToken);

			// Assert
			Assert.NotEqual(rsaBefore, rsaAfter);
			Assert.True(probe.Connected, probe.Error);
			Assert.Equal(lab.Target.HostKeyFingerprintSha256, probe.HostKeyFingerprintSha256);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies the escape hatch after a rotation: <see cref="SshHostKeyVerificationMode.AcceptAny"/> connects to the rotated server and logs the fingerprint it accepted without checking, which is the
	/// new key, as a warning.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task AcceptAny_AfterARotation_ConnectsAndLogsTheNewFingerprintAsUnverified()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			await lab.RotateHostKeysAsync(cancellationToken: testToken);
			string rotated = await lab.ReadHostKeyFingerprintAsync("ecdsa", testToken);
			using LabClient client = LabClient.Create(lab.Target, configureSsh: ssh => ssh.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny);

			// Act
			DeviceProbeResult probe = await client.Client.TestConnectionAsync(client.Target, testToken);

			// Assert
			Assert.True(probe.Connected, probe.Error);
			Assert.Equal(rotated, probe.HostKeyFingerprintSha256);
			Assert.Contains(client.Logs.Entries, entry => entry.StartsWith("[Warning]", StringComparison.Ordinal) && entry.Contains($"SHA256:{rotated}", StringComparison.Ordinal) && entry.Contains("without verification", StringComparison.Ordinal));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}
}
