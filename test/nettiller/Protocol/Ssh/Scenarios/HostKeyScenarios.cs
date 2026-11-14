// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Host-key pinning: a match connects, a mismatch is refused before any login, a rotation set accepts either key, and strict mode without a pin opens no socket.
/// </summary>
internal static class HostKeyScenarios
{
	/// <summary>A pin that matches the key of the server connects.</summary>
	internal static async Task PinMatchConnectsAsync(SshScenarioEndpoint endpoint, CancellationToken cancellationToken)
	{
		await using IDeviceTransport transport = await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(), cancellationToken);

		Assert.True(transport.IsAlive);
		Assert.Equal(endpoint.FingerprintSha256, ((SshShellTransport)transport).Details.HostKeyFingerprintSha256);
	}

	/// <summary>A pin that does not match is refused with the key the server presented, and no login is attempted.</summary>
	internal static async Task PinMismatchIsRefusedAsync(SshScenarioEndpoint endpoint, string otherFingerprint, Func<int>? loginAttempts, CancellationToken cancellationToken)
	{
		Assert.NotEqual(endpoint.FingerprintSha256, otherFingerprint);
		int before = loginAttempts?.Invoke() ?? 0;
		SshOptions options = SshHarness.Pinned(endpoint.Host, endpoint.Port, otherFingerprint);

		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(
			async () => await SshHarness.Factory(options).CreateAsync(endpoint.Request(), cancellationToken));

		Assert.Equal(endpoint.FingerprintSha256, failure.PresentedFingerprintSha256);
		Assert.DoesNotContain(endpoint.Password, failure.ToString(), StringComparison.Ordinal);
		Assert.Equal(before, loginAttempts?.Invoke() ?? 0);
	}

	/// <summary>A pin that lists the old and the new key accepts a server that presents either.</summary>
	internal static async Task RotationSetAcceptsTheKeyOfTheServerAsync(SshScenarioEndpoint endpoint, string otherFingerprint, CancellationToken cancellationToken)
	{
		foreach (string pin in (string[])[endpoint.FingerprintSha256 + "," + otherFingerprint, otherFingerprint + ", " + endpoint.FingerprintSha256, "SHA256:" + otherFingerprint + ";SHA256:" + endpoint.FingerprintSha256 + "="])
		{
			SshOptions options = SshHarness.Pinned(endpoint.Host, endpoint.Port, pin);
			await using IDeviceTransport transport = await SshHarness.Factory(options).CreateAsync(endpoint.Request(), cancellationToken);
			Assert.True(transport.IsAlive);
		}
	}

	/// <summary>A rotation set that no longer names the key of the server is refused, naming the key that was presented.</summary>
	internal static async Task RotationSetWithoutTheKeyOfTheServerIsRefusedAsync(SshScenarioEndpoint endpoint, string firstOtherFingerprint, string secondOtherFingerprint, CancellationToken cancellationToken)
	{
		SshOptions options = SshHarness.Pinned(endpoint.Host, endpoint.Port, firstOtherFingerprint + "," + secondOtherFingerprint);

		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(
			async () => await SshHarness.Factory(options).CreateAsync(endpoint.Request(), cancellationToken));

		Assert.Equal(endpoint.FingerprintSha256, failure.PresentedFingerprintSha256);
	}

	/// <summary>With verification off, any key is accepted and the connection works.</summary>
	internal static async Task VerificationOffAcceptsAnyKeyAsync(SshScenarioEndpoint endpoint, CancellationToken cancellationToken)
	{
		SshOptions options = new() { HostKeyVerification = SshHostKeyVerificationMode.AcceptAny };

		await using IDeviceTransport transport = await SshHarness.Factory(options).CreateAsync(endpoint.Request(), cancellationToken);

		Assert.True(transport.IsAlive);
		Assert.Equal(endpoint.FingerprintSha256, ((SshShellTransport)transport).Details.HostKeyFingerprintSha256);
	}

	/// <summary>Strict mode with no pin for the endpoint is refused before a socket is opened.</summary>
	internal static async Task StrictWithoutAPinOpensNoSocketAsync(SshScenarioEndpoint endpoint, Func<int> acceptedConnections, CancellationToken cancellationToken)
	{
		int before = acceptedConnections();

		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(
			async () => await SshHarness.Factory(new SshOptions()).CreateAsync(endpoint.Request(), cancellationToken));

		Assert.Contains(endpoint.PinKey, failure.Message, StringComparison.Ordinal);
		Assert.Equal(before, acceptedConnections());
	}

	/// <summary>A pin written in the form that survives configuration binding (<c>host@port</c>) and a pin for the bare host (every port) both match.</summary>
	internal static async Task PinKeyFormsMatchAsync(SshScenarioEndpoint endpoint, CancellationToken cancellationToken)
	{
		foreach (string key in (string[])[HostKeyPins.ConfigurationEndpointKey(endpoint.Host, endpoint.Port), endpoint.Host])
		{
			SshOptions options = new();
			options.HostKeyFingerprints[key] = endpoint.FingerprintSha256;
			await using IDeviceTransport transport = await SshHarness.Factory(options).CreateAsync(endpoint.Request(), cancellationToken);
			Assert.True(transport.IsAlive);
		}
	}
}
