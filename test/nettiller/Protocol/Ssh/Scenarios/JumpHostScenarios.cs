// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The jump host: the device is reached through a bastion, the pin of the device is checked against the key of the device and not of the bastion, and the pin of the bastion is its own.
/// </summary>
internal static class JumpHostScenarios
{
	/// <summary>Creates options for a connection through a bastion.</summary>
	/// <param name="bastion">The bastion.</param>
	/// <param name="device">The device behind it, as the bastion reaches it.</param>
	/// <param name="bastionPin">The fingerprint to pin for the bastion; <see langword="null"/> for its real one, empty for none.</param>
	/// <param name="devicePin">The fingerprint to pin for the device; <see langword="null"/> for its real one, empty for none.</param>
	/// <param name="bastionPassword">The password for the bastion; <see langword="null"/> for the real one.</param>
	/// <returns>The options.</returns>
	internal static SshOptions Options(SshScenarioEndpoint bastion, SshScenarioEndpoint device, string? bastionPin = null, string? devicePin = null, string? bastionPassword = null)
	{
		SshOptions options = new()
		{
			JumpHost = new SshJumpHostOptions { Host = bastion.Host, Port = bastion.Port, Username = bastion.User, Password = bastionPassword ?? bastion.Password },
		};
		if (bastionPin is not { Length: 0 })
		{
			options.HostKeyFingerprints[bastion.PinKey] = bastionPin ?? bastion.FingerprintSha256;
		}

		if (devicePin is not { Length: 0 })
		{
			options.HostKeyFingerprints[device.PinKey] = devicePin ?? device.FingerprintSha256;
		}

		return options;
	}

	/// <summary>The device answers through the bastion, and closing the transport closes both connections.</summary>
	internal static async Task ConnectsThroughTheBastionAsync(SshScenarioEndpoint bastion, SshScenarioEndpoint device, Func<bool>? bothEnded, CancellationToken cancellationToken)
	{
		IDeviceTransport transport = await SshHarness.Factory(Options(bastion, device)).CreateAsync(device.Request(), cancellationToken);
		try
		{
			await AuthenticationScenarios.AssertShellAnswersAsync(transport, cancellationToken);
			Assert.Equal(device.FingerprintSha256, ((SshShellTransport)transport).Details.HostKeyFingerprintSha256);
		}
		finally
		{
			await transport.DisposeAsync();
		}

		if (bothEnded is not null)
		{
			Assert.True(await StreamReading.PollAsync(bothEnded, TimeSpan.FromSeconds(10), cancellationToken), "A connection to the bastion or the device was left open after the transport was disposed.");
		}
	}

	/// <summary>A wrong pin on the device is refused with the key of the device, not the key of the bastion.</summary>
	internal static async Task DevicePinMismatchIsRefusedAsync(SshScenarioEndpoint bastion, SshScenarioEndpoint device, string otherFingerprint, CancellationToken cancellationToken)
	{
		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(
			async () => await SshHarness.Factory(Options(bastion, device, devicePin: otherFingerprint)).CreateAsync(device.Request(), cancellationToken));

		Assert.Equal(device.FingerprintSha256, failure.PresentedFingerprintSha256);
		Assert.Contains(device.PinKey, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>A wrong pin on the bastion is refused with the key of the bastion, and the device is never contacted.</summary>
	internal static async Task BastionPinMismatchIsRefusedAsync(SshScenarioEndpoint bastion, SshScenarioEndpoint device, string otherFingerprint, Func<int>? deviceConnections, CancellationToken cancellationToken)
	{
		int before = deviceConnections?.Invoke() ?? 0;

		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(
			async () => await SshHarness.Factory(Options(bastion, device, bastionPin: otherFingerprint)).CreateAsync(device.Request(), cancellationToken));

		Assert.Equal(bastion.FingerprintSha256, failure.PresentedFingerprintSha256);
		Assert.Equal(before, deviceConnections?.Invoke() ?? 0);
	}

	/// <summary>Strict mode with no pin for the bastion is a configuration error that lists the missing pin, reported before a socket is opened to either.</summary>
	internal static async Task MissingBastionPinOpensNoSocketAsync(SshScenarioEndpoint bastion, SshScenarioEndpoint device, Func<int> bastionConnections, CancellationToken cancellationToken)
	{
		int before = bastionConnections();

		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(
			async () => await SshHarness.Factory(Options(bastion, device, bastionPin: string.Empty)).CreateAsync(device.Request(), cancellationToken));

		Assert.Contains(bastion.PinKey, string.Join(' ', failure.Failures), StringComparison.Ordinal);
		Assert.Equal(before, bastionConnections());
	}

	/// <summary>A wrong password for the bastion is an authentication failure that names the jump host and does not repeat the password.</summary>
	internal static async Task BastionAuthenticationFailureNamesTheJumpHostAsync(SshScenarioEndpoint bastion, SshScenarioEndpoint device, CancellationToken cancellationToken)
	{
		const string wrong = "wrong-bastion-password-52d1";

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshHarness.Factory(Options(bastion, device, bastionPassword: wrong)).CreateAsync(device.Request(), cancellationToken));

		Assert.Contains("jump host", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain(wrong, failure.ToString(), StringComparison.Ordinal);
	}
}
