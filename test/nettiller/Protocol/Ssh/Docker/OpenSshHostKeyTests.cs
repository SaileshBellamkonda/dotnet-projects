// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Host key pinning against a real OpenSSH server whose host keys are replaced between two connections of a client that pinned the old key.
/// </summary>
/// <param name="fixture">The container of the Docker tier.</param>
[Trait("Category", "Docker")]
[Collection(OpenSshCollection.NAME)]
public sealed class OpenSshHostKeyTests(OpenSshLabFixture fixture)
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	private const string UNRELATED_FINGERPRINT = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

	/// <summary>The pin of the server's key connects; a pin of another key is refused with the key the server presented and without any login attempt.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Pin_MatchConnects_AndMismatchIsRefusedBeforeAnyLogin()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();
		SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
		int loginsBefore = await lab.CountLogAsync("Accepted|Failed", ct);

		await HostKeyScenarios.PinMatchConnectsAsync(endpoint, ct);
		int loginsAfterMatch = await lab.WaitForLogCountAsync("Accepted|Failed", loginsBefore + 1, ct);
		await HostKeyScenarios.PinMismatchIsRefusedAsync(endpoint, UNRELATED_FINGERPRINT, loginAttempts: null, ct);
		await lab.SyncLogAsync(ct);

		// One login (the match). The refused connection closed before authentication: no accepted and no failed login for it.
		Assert.Equal(loginsBefore + 1, loginsAfterMatch);
		Assert.Equal(loginsBefore + 1, await lab.CountLogAsync("Accepted|Failed", ct));
	}

	/// <summary>
	/// A full rotation (all three host keys replaced, <c>sshd</c> reloaded): the client that pinned the old key is refused with the fingerprint of the NEW key, without a credential having been
	/// sent; a pin of the new key works; a pin that lists both keys works and a list of two other keys is refused; and putting the old keys back makes the old pin work again.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RotatedHostKeys_AreRefusedWithTheNewFingerprint_UntilTheNewKeyIsPinned_AndARotationSetCoversBoth()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();
		string original = lab.Target.HostKeyFingerprintSha256;

		try
		{
			int loginsBefore = await lab.CountLogAsync("Failed password|Accepted password", ct);
			await lab.RotateHostKeysAsync(cancellationToken: ct);
			string rotated = await lab.ReadHostKeyFingerprintAsync("ed25519", ct);
			Assert.NotEqual(original, rotated);
			SshScenarioEndpoint oldKey = OpenSshLabFixture.EndpointOf(lab);
			SshScenarioEndpoint newKey = oldKey with { FingerprintSha256 = rotated };

			// The old pin meets the new key: the failure carries the key that was presented, and sshd saw no login.
			DeviceHostKeyException refused = await Assert.ThrowsAsync<DeviceHostKeyException>(async () => await SshHarness.Factory(oldKey.Pinned()).CreateAsync(oldKey.Request(), ct));
			Assert.Equal(rotated, refused.PresentedFingerprintSha256);
			Assert.Contains($"SHA256:{rotated}", refused.Message, StringComparison.Ordinal);
			await lab.SyncLogAsync(ct);
			Assert.Equal(loginsBefore, await lab.CountLogAsync("Failed password|Accepted password", ct));

			await HostKeyScenarios.PinMatchConnectsAsync(newKey, ct);
			await HostKeyScenarios.RotationSetAcceptsTheKeyOfTheServerAsync(newKey, original, ct);
			await HostKeyScenarios.RotationSetWithoutTheKeyOfTheServerIsRefusedAsync(newKey, original, UNRELATED_FINGERPRINT, ct);
			await HostKeyScenarios.VerificationOffAcceptsAnyKeyAsync(newKey, ct);

			await lab.RestoreAsync(ct);
			await HostKeyScenarios.PinMatchConnectsAsync(oldKey, ct);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>Replacing only the RSA and ECDSA host keys leaves a client that pinned the ed25519 key undisturbed: the pin is the key the server presents, and the library negotiates ed25519 first.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RotatingOnlyOtherKeyTypes_LeavesThePinnedEd25519KeyValid()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();

		try
		{
			string rsaBefore = await lab.ReadHostKeyFingerprintAsync("rsa", ct);

			await lab.RotateHostKeysAsync(["rsa", "ecdsa"], ct);

			Assert.NotEqual(rsaBefore, await lab.ReadHostKeyFingerprintAsync("rsa", ct));
			await HostKeyScenarios.PinMatchConnectsAsync(OpenSshLabFixture.EndpointOf(lab), ct);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}
}
