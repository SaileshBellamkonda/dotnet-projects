// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the failures a session raises when a change of mode did not happen: what each one is classified as, that none of them carries the command, the prompt, the secret or the device text, that the
/// messages of different transitions differ, and that the session stays usable afterwards.
/// </summary>
/// <remarks>The scenarios run on the generic modal device, on the Linux and ASA scripts, and on the candidate device; the tests assert types, kinds and properties of the exceptions, never the words of a message.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ModeFailureTests
{
	private const string DEVICE_SECRET = "device-secret-1";

	private const string TYPED_SECRET = "typed-secret-2";

	private const string CANDIDATE_LINE = "left-by-an-earlier-session";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the names of the scenarios that end in a mode failure.</summary>
	/// <returns>One row per scenario.</returns>
	public static TheoryData<string> Scenarios() =>
	[
		"wrong-enable-secret",
		"leave-enable-refused",
		"enter-config-refused",
		"leave-config-refused",
		"linux-elevation",
		"asa-enable-at-open",
		"candidate-cannot-be-discarded",
	];

	/// <summary>
	/// Verifies that a device which stays privileged after the command that leaves the privileged mode is a mode failure that cannot be retried, whose kind is not the enable kind, and that the session stays usable.
	/// </summary>
	[Fact]
	public async Task ExitEnableModeAsync_WhenTheDeviceStaysPrivileged_ThrowsAModeFailure()
	{
		// Arrange
		ModalDevice device = new(_time, PlatformMode.Enable);
		_ = device.Show("disable");
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time);

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.ExitEnableModeAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Unknown, failure.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies, for each failure of a change of mode, that the message and the string of the exception hold none of the secrets that were involved, the host name, the command that was sent, the word
	/// <c>Password</c>, or a percent sign that starts a device error, and that the message is one line of plain text that ends with a period and is neither empty nor long.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task ModeFailures_NeverCarryCommandPromptSecretOrDeviceText(string scenario)
	{
		// Arrange
		// Act
		(DeviceModeException failure, string[] forbidden) = await FailAsync(scenario);

		// Assert
		string[] everywhere = [.. forbidden, "Password", "% "];
		Assert.All(everywhere, text => Assert.DoesNotContain(text, failure.Message, StringComparison.Ordinal));
		string described = failure.ToString().Replace(failure.StackTrace ?? string.Empty, string.Empty, StringComparison.Ordinal);
		Assert.All(everywhere, text => Assert.DoesNotContain(text, described, StringComparison.Ordinal));
		Assert.Null(failure.InnerException);
		Assert.DoesNotContain('\r', failure.Message);
		Assert.DoesNotContain('\n', failure.Message);
		Assert.Equal(failure.Message.Trim(), failure.Message);
		Assert.InRange(failure.Message.Length, 10, 200);
		Assert.EndsWith(".", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the failure to leave the privileged mode, the failure to enter the configuration mode, and the failure to leave it are told apart by their messages, so that a reader of a log can tell which
	/// transition failed.
	/// </summary>
	[Fact]
	public async Task ModeFailures_AreDistinguishableByTransition()
	{
		// Arrange
		// Act
		(DeviceModeException leaveEnable, _) = await FailAsync("leave-enable-refused");
		(DeviceModeException enterConfig, _) = await FailAsync("enter-config-refused");
		(DeviceModeException leaveConfig, _) = await FailAsync("leave-config-refused");

		// Assert
		string[] messages = [leaveEnable.Message, enterConfig.Message, leaveConfig.Message];
		Assert.Equal(3, messages.Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// Verifies that a failure to enter the privileged mode with a wrong secret is classified as a failed authentication that is not retriable and leaves the device unchanged, whatever the platform: IOS, the Linux
	/// shell and the ASA.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	[Theory]
	[InlineData("wrong-enable-secret")]
	[InlineData("linux-elevation")]
	[InlineData("asa-enable-at-open")]
	public async Task WrongSecretFailures_AreAuthenticationFailuresOfTheEnableKind(string scenario)
	{
		// Arrange
		// Act
		(DeviceModeException failure, _) = await FailAsync(scenario);

		// Assert
		Assert.Equal(DeviceModeKind.Enable, failure.Kind);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that the failures to change the configuration mode are classified as a failed change of mode that is not retriable and leaves the state of the device unknown.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	[Theory]
	[InlineData("enter-config-refused")]
	[InlineData("leave-config-refused")]
	[InlineData("candidate-cannot-be-discarded")]
	public async Task ConfigModeFailures_AreModeChangeFailuresOfTheConfigKind(string scenario)
	{
		// Arrange
		// Act
		(DeviceModeException failure, _) = await FailAsync(scenario);

		// Assert
		Assert.Equal(DeviceModeKind.Config, failure.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that the text of a failed elevation is fixed: two failures with different wrong secrets, on the same platform, have the same message, and neither secret is in it.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("linux")]
	[InlineData("cisco_asa")]
	public async Task EnableAsync_WithDifferentWrongSecrets_ReportsTheSameFixedMessage(string deviceType)
	{
		// Arrange
		// Act
		DeviceModeException first = await ElevateWithSecretAsync(deviceType, "first-typed-secret");
		DeviceModeException second = await ElevateWithSecretAsync(deviceType, "second-typed-secret");

		// Assert
		Assert.False(string.IsNullOrWhiteSpace(first.Message));
		Assert.Equal(first.Message, second.Message);
		Assert.DoesNotContain("typed-secret", first.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a device which accepts the enable command but neither asks for a secret nor changes its prompt does not produce a mode failure: the wait for the answer ends as a read timeout that can be retried,
	/// whose effect on the device is unknown.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenTheDeviceNeitherAsksNorChangesMode_EndsAsAReadTimeout()
	{
		// Arrange
		ModalDevice device = new(_time);
		_ = device.Show("enable");
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time);

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ReadTimeout, failure.FailureKind);
		Assert.True(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a configuration set whose closing exit does not leave the mode is a failure of the configuration mode, not a failure of the lines, and that the session still knows where the shell is.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheClosingExitFails_IsAConfigModeFailure_AndTheShellStateIsKnown()
	{
		// Arrange
		ModalDevice device = new(_time, PlatformMode.Enable);
		_ = device.Show("end");
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time);

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(["description uplink"], null, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, failure.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, failure.FailureKind);
		Assert.True(session.IsShellStateKnown);
	}

	private async Task<(DeviceModeException Failure, string[] Forbidden)> FailAsync(string scenario)
	{
		switch (scenario)
		{
			case "wrong-enable-secret":
			{
				ModalDevice device = new(_time, secret: DEVICE_SECRET);
				await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time, secret: TYPED_SECRET);
				DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));
				return (failure, [DEVICE_SECRET, TYPED_SECRET, "router"]);
			}

			case "leave-enable-refused":
			{
				ModalDevice device = new(_time, PlatformMode.Enable);
				_ = device.Show("disable");
				await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time);
				DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.ExitEnableModeAsync(Ct));
				return (failure, ["router", "disable"]);
			}

			case "enter-config-refused":
			{
				ModalDevice device = new(_time);
				await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time);
				DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnterConfigModeAsync(cancellationToken: Ct));
				return (failure, ["router", "configure terminal"]);
			}

			case "leave-config-refused":
			{
				ModalDevice device = new(_time, PlatformMode.Config);
				_ = device.Show("end");
				await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time);
				DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.ExitConfigModeAsync(Ct));
				return (failure, ["router"]);
			}

			case "linux-elevation":
			{
				LinuxShellScript shell = new("opsuser", sudoPassword: DEVICE_SECRET);
				ScriptedDeviceTransport transport = shell.Attach(_time);
				await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("linux", _time, secret: TYPED_SECRET));
				DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));
				return (failure, [DEVICE_SECRET, TYPED_SECRET, "linux01", "opsuser", "sudo -s"]);
			}

			case "asa-enable-at-open":
			{
				AsaScript device = new("ciscoasa", enableSecret: DEVICE_SECRET);
				ScriptedDeviceTransport transport = device.Attach(_time);
				DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, secret: TYPED_SECRET)));
				return (failure, [DEVICE_SECRET, TYPED_SECRET, "ciscoasa"]);
			}

			case "candidate-cannot-be-discarded":
			{
				PlatformDescriptor descriptor = CandidateDescriptors.Base() with
				{
					Commit = CandidateDescriptors.Base().Commit with
					{
						Lifetime = CandidateLifetime.Persistent,
						Reject = RejectModel.DiscardsAll,
						DiscardOnEntry = true,
						DiscardOnExit = true,
						DiscardCommand = "discard",
						DirtyPattern = @"\*#[ \t]*\z",
					},
				};
				CandidateDevice device = new(_time) { ShowsDirtyMarker = true, IgnoresDiscard = true };
				device.Candidate.Add(CANDIDATE_LINE);
				await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);
				DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true }, Ct));
				return (failure, [CANDIDATE_LINE]);
			}

			default:
				throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "No such scenario.");
		}
	}

	private async Task<DeviceModeException> ElevateWithSecretAsync(string deviceType, string typed)
	{
		switch (deviceType)
		{
			case "cisco_ios":
			{
				ModalDevice device = new(_time, secret: DEVICE_SECRET);
				await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time, secret: typed);
				return await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));
			}

			case "linux":
			{
				LinuxShellScript shell = new(sudoPassword: DEVICE_SECRET);
				ScriptedDeviceTransport transport = shell.Attach(_time);
				await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("linux", _time, secret: typed));
				return await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));
			}

			default:
			{
				AsaScript device = new("ciscoasa", enableSecret: DEVICE_SECRET);
				ScriptedDeviceTransport transport = device.Attach(_time);
				return await Assert.ThrowsAsync<DeviceModeException>(() => TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, secret: typed)));
			}
		}
	}
}
