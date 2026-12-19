// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of the quiet windows a session pays while it opens: the channel is watched for the settle time before the engine writes again, once, and never twice in a row.
/// </summary>
/// <remarks>
/// <para>
/// The fake clock makes the cost of a window exact: a wait with nothing to read advances it by the whole wait. A device that answers at once, with a complete prompt, therefore costs the settle time of
/// the read once for every read that is followed by a write, plus the one of the last read, which the first command of the caller would otherwise meet. A command that the engine writes only to
/// synchronize on its echo (the setup steps, the lines of a configuration) is followed by the read of its reply, and that read has the window: the window after the echo would watch the same silence a second time.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SetupQuietWindowTests
{
	private static readonly TimeSpan _settle = TimeSpan.FromMilliseconds(200);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the device types of the catalogue of scripted devices.</summary>
	public static TheoryData<string> Platforms => [.. SetupLatencyDevices.All.Select(static device => device.Id)];

	/// <summary>Gets the device types of the catalogue whose session can enter the configuration mode.</summary>
	public static TheoryData<string> ConfigurablePlatforms => [.. SetupLatencyDevices.All.Where(static device => device.HasConfigMode).Select(static device => device.Id)];

	private static int WindowsInARow(IReadOnlyList<string> events)
	{
		int doubled = 0;
		bool afterWindow = false;
		foreach (string line in events)
		{
			if (line.Contains(" write ", StringComparison.Ordinal))
			{
				afterWindow = false;
			}
			else if (line.Contains(" wait ", StringComparison.Ordinal) && line.Contains("-> False", StringComparison.Ordinal))
			{
				if (afterWindow)
				{
					doubled++;
				}

				afterWindow = true;
			}
		}

		return doubled;
	}

	/// <summary>
	/// Verifies, for every platform family, that opening a session, running a command, and closing it never waits for a quiet channel twice in a row: after a quiet window the engine writes, or the operation ends.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(Platforms))]
	public async Task Session_OnEveryPlatform_NeverWaitsForAQuietChannelTwiceInARow(string deviceType)
	{
		// Arrange
		LatencyDevice device = SetupLatencyDevices.All.Single(candidate => candidate.Id == deviceType);
		WallClockTransport transport = device.Play(_time, sleep: false);

		// Act
		DeviceSession session = await DeviceSession.CreateAsync(transport, SetupLatencyDevices.Options(deviceType, _time), Ct);
		_ = await session.SendCommandAsync(device.Command, null, Ct);
		await session.DisposeAsync();

		// Assert
		Assert.Equal(0, WindowsInARow(transport.Events));
	}

	/// <summary>
	/// Verifies, for every platform family that has a configuration mode, that entering the mode, sending a line, and leaving the mode never wait for a quiet channel twice in a row.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(ConfigurablePlatforms))]
	public async Task Session_InConfigurationMode_NeverWaitsForAQuietChannelTwiceInARow(string deviceType)
	{
		// Arrange
		LatencyDevice device = SetupLatencyDevices.All.Single(candidate => candidate.Id == deviceType);
		WallClockTransport transport = device.Play(_time, sleep: false);
		DeviceSession session = await DeviceSession.CreateAsync(transport, SetupLatencyDevices.Options(deviceType, _time), Ct);

		// Act
		_ = await session.EnterConfigModeAsync(null, Ct);
		_ = await session.SendConfigAsync(["hostname probe"], new ConfigOptions { ErrorPattern = session.Driver.DefaultErrorPattern.Length == 0 ? string.Empty : null }, Ct);
		_ = await session.ExitConfigModeAsync(Ct);
		await session.DisposeAsync();

		// Assert
		Assert.Equal(0, WindowsInARow(transport.Events));
	}

	/// <summary>
	/// Verifies that the login exchange of a firewall without an enable secret (<c>login</c>, user name, password) never waits for a quiet channel twice in a row.
	/// </summary>
	[Fact]
	public async Task OpenAsync_OnAFirewallWithoutAPrivilegedModeSecret_NeverWaitsForAQuietChannelTwiceInARow()
	{
		// Arrange
		AsaScript script = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		WallClockTransport transport = new LatencyDevice("cisco_asa", script.Attach, "show version").Play(_time, sleep: false);

		// Act
		DeviceSession session = await DeviceSession.CreateAsync(transport, TestSessions.Options("cisco_asa", _time, secret: null), Ct);
		await session.DisposeAsync();

		// Assert
		Assert.Contains(transport.Events, static line => line.EndsWith("write  login\\n", StringComparison.Ordinal));
		Assert.Equal(0, WindowsInARow(transport.Events));
	}

	/// <summary>
	/// Verifies that a setup step that reads the echo of its command and then its prompt costs one window, so a session that writes four times (Enter, Enter, two steps) pays four.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithAnEchoVerifiedStep_PaysOneWindowForEveryWrite()
	{
		// Arrange
		ModalDevice device = new(_time);

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time);

		// Assert
		Assert.Equal(["\n", "\n", "terminal width 511\n", "terminal length 0\n"], device.Transport.Writes);
		Assert.Equal(_settle * device.Transport.Writes.Count, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a step that reads the echo of its command and then waits for a text costs one window as well.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithAnEchoVerifiedStepThatExpectsText_PaysOneWindowForEveryWrite()
	{
		// Arrange
		ModalDevice device = new(_time);
		device.Show("set page off", "page is off");
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		PlatformDescriptor descriptor = ios with { Setup = [new SetupStep { Command = "set page off", Expect = "is off" }] };

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, device.Transport, _time);

		// Assert
		Assert.Equal(["\n", "\n", "set page off\n"], device.Transport.Writes);
		Assert.Equal(_settle * device.Transport.Writes.Count, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a step that asks for no quiet period after it gets none: the read of its echo does not add one, so the session pays a window for the two Enter keys and none for the step.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithAStepThatNeedsNoQuietPeriod_PaysNoneAfterIt()
	{
		// Arrange
		ModalDevice device = new(_time);
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		PlatformDescriptor descriptor = ios with { Setup = [new SetupStep { Command = "terminal length 0", Settle = TimeSpan.Zero }] };

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, device.Transport, _time);

		// Assert
		Assert.Equal(["\n", "\n", "terminal length 0\n"], device.Transport.Writes);
		Assert.Equal(_settle * 2, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a device which draws the echo and the prompt of a step a second time, within the window, leaves nothing behind: the first command of the caller gets only its own reply.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheDeviceDrawsTheEchoAndThePromptAgain_LeavesNothingForTheFirstCommand()
	{
		// Arrange
		ModalDevice device = new(_time);
		device.Show("show test", "line one", "line two");
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = device.Transport.Responder;
		device.Transport.Responder = write => write == "terminal length 0\n"
			? [.. inner?.Invoke(write) ?? [], new ScriptChunk("terminal length 0\r\nrouter>", TimeSpan.FromMilliseconds(100))]
			: inner?.Invoke(write);

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time);
		CommandResult result = await session.SendCommandAsync("show test", null, Ct);

		// Assert
		Assert.Equal("line one\nline two", result.Output.ReplaceLineEndings("\n").Trim());
		Assert.Equal("router>", result.Prompt);
	}

	/// <summary>
	/// Verifies that the read of an echo has no settle of its own, ends at the command text, and keeps the time budget it was given.
	/// </summary>
	[Fact]
	public void EchoOf_ReadsTheCommandWithoutASettle()
	{
		// Arrange
		TimeSpan budget = TimeSpan.FromSeconds(7);

		// Act
		DriverRead read = DescriptorFlows.EchoOf("  show (this)  ", budget);

		// Assert
		Assert.Equal(TimeSpan.Zero, read.Settle);
		Assert.Equal(budget, read.Timeout);
		Assert.False(read.EndsAtPrompt);
		ReadPattern pattern = Assert.Single(read.Patterns);
		Assert.Equal(ReadPatternRole.Expect, pattern.Role);
		Assert.Matches(pattern.Pattern, "router> show (this)");
		Assert.DoesNotMatch(pattern.Pattern, "router> show this");
	}
}
