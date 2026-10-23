// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of the platforms whose prompt is one line that shows the mode and whose configuration applies at once: they trust the prompt that ends the reply to a mode command
/// (<see cref="PromptSpec.TrustsReplyPrompt"/>) when the read of the reply settled for the quiet window of the mode checks, so no Enter asks for the mode again after it, and a reply that does not
/// show the mode asked for still fails at once.
/// </summary>
/// <remarks>
/// <para>
/// The fake clock makes the cost of each read exact: a mode operation reads with the quiet window of the mode checks (200 ms), so each Enter that asks for the prompt costs one window and the reply
/// to the mode command costs another. The window that settles the reply is what lets a prompt drawn again inside it win over the first one.
/// </para>
/// <para>
/// A configuration set reads with the settle time of commands (none), so a prompt drawn again a moment later would not be seen: it reads the prompt back after each mode command, which costs a round
/// trip and no window.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TrustedReplyPromptTests
{
	private static readonly TimeSpan _window = TimeSpan.FromMilliseconds(200);

	private static readonly IReadOnlyList<TrustingDevice> _devices =
	[
		new("cisco_ios", static time => new CiscoIosScript("router", startPrivileged: true).Attach(time), "router#", "router(config)#", "configure terminal", "end", "exit"),
		new("cisco_nxos", static time => new NxosScript("switch", startPrivileged: true).Attach(time), "switch#", "switch(config)#", "configure terminal", "end", "exit"),
		new("arista_eos", static time => new EosScript("arista1", startPrivileged: true).Attach(time), "arista1#", "arista1(config)#", "configure terminal", "end", "exit", EnterEndsAtThePrompt: false),
		new("frr", static time => new FrrScript().Attach(time), "n1# ", "n1(config)# ", "configure terminal", "end", "exit"),
		new("huawei", static time => new HuaweiScript().Attach(time), "<HUAWEI>", "[HUAWEI]", "system-view", "return", "quit"),
	];

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the device types of the platforms that trust the prompt of a reply and have one prompt line.</summary>
	public static TheoryData<string> TrustingPlatforms => [.. _devices.Select(static device => device.DeviceType)];

	/// <summary>Gets the device types of those platforms whose reply to the command that enters the mode ends at a prompt (one platform reads it up to an expected text).</summary>
	public static TheoryData<string> EnterEndsAtAPromptPlatforms => [.. _devices.Where(static device => device.EnterEndsAtThePrompt).Select(static device => device.DeviceType)];

	private static TrustingDevice Device(string deviceType) => _devices.Single(device => device.DeviceType == deviceType);

	private static string[] Writes(ScriptedDeviceTransport transport, int from) => [.. transport.Writes.Skip(from)];

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenAsync(TrustingDevice device)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(device.DeviceType, transport, _time);
		return (session, transport);
	}

	/// <summary>
	/// Verifies, for every platform that trusts the reply prompt, that entering the configuration mode asks for the prompt once, before the command, and takes the mode from the prompt that ends the
	/// reply: two quiet windows, one fewer than a platform that reads the prompt again. A reply read up to an expected text keeps the Enter after it.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(TrustingPlatforms))]
	public async Task EnterConfigModeAsync_OnAPlatformThatTrustsTheReplyPrompt_WritesNoEnterAfterTheCommand(string deviceType)
	{
		// Arrange
		TrustingDevice device = Device(deviceType);
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync(device);
		await using DeviceSession scope = session;
		int before = transport.Writes.Count;
		TimeSpan start = _time.Elapsed;

		// Act
		_ = await session.EnterConfigModeAsync(null, Ct);

		// Assert
		string[] expected = device.EnterEndsAtThePrompt ? ["\n", device.Enter + "\n"] : ["\n", device.Enter + "\n", "\n"];
		Assert.Equal(expected, Writes(transport, before));
		Assert.Equal(_window * expected.Length, _time.Elapsed - start);
	}

	/// <summary>
	/// Verifies, for every platform that trusts the reply prompt, that leaving the configuration mode asks for the prompt once, before the command, and takes the mode from the prompt that ends the
	/// reply: two quiet windows instead of three.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(TrustingPlatforms))]
	public async Task ExitConfigModeAsync_OnAPlatformThatTrustsTheReplyPrompt_WritesNoEnterAfterTheCommand(string deviceType)
	{
		// Arrange
		TrustingDevice device = Device(deviceType);
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync(device);
		await using DeviceSession scope = session;
		_ = await session.EnterConfigModeAsync(null, Ct);
		int before = transport.Writes.Count;
		TimeSpan start = _time.Elapsed;

		// Act
		_ = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(["\n", device.Leave + "\n"], Writes(transport, before));
		Assert.Equal(_window * 2, _time.Elapsed - start);
		Assert.False(await session.IsInConfigModeAsync(Ct));
	}

	/// <summary>
	/// Verifies, for every platform that trusts the reply prompt, that a close in the configuration mode asks for the prompt once, then leaves the mode and logs out without asking again.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(TrustingPlatforms))]
	public async Task DisposeAsync_InTheConfigurationMode_AsksForThePromptOnceBeforeLeavingIt(string deviceType)
	{
		// Arrange
		TrustingDevice device = Device(deviceType);
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync(device);
		_ = await session.EnterConfigModeAsync(null, Ct);
		int before = transport.Writes.Count;
		TimeSpan start = _time.Elapsed;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", device.Leave + "\n", device.Logout + "\n"], Writes(transport, before));
		Assert.Equal(_window * 2, _time.Elapsed - start);
	}

	/// <summary>
	/// Verifies that a command the device ignores, answering with the prompt it had, fails the enter at once from that reply: nothing is written after it.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(EnterEndsAtAPromptPlatforms))]
	public async Task EnterConfigModeAsync_WhenTheReplyShowsTheOldPrompt_ThrowsWithoutAnotherEnter(string deviceType)
	{
		// Arrange
		TrustingDevice device = Device(deviceType);
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync(device);
		await using DeviceSession scope = session;
		_ = transport.On(device.Enter + "\n", device.Enter + "\r\n" + device.BasePrompt);
		int before = transport.Writes.Count;

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnterConfigModeAsync(null, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.Equal(["\n", device.Enter + "\n"], Writes(transport, before));
	}

	/// <summary>
	/// Verifies that a command the device refuses with an error line and the prompt it had fails the enter at once from that reply.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(EnterEndsAtAPromptPlatforms))]
	public async Task EnterConfigModeAsync_WhenTheDeviceRefusesTheCommand_ThrowsWithoutAnotherEnter(string deviceType)
	{
		// Arrange
		TrustingDevice device = Device(deviceType);
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync(device);
		await using DeviceSession scope = session;
		_ = transport.On(device.Enter + "\n", device.Enter + "\r\n% Command authorization failed.\r\n" + device.BasePrompt);
		int before = transport.Writes.Count;

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnterConfigModeAsync(null, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.Equal(["\n", device.Enter + "\n"], Writes(transport, before));
	}

	/// <summary>
	/// Verifies, for every platform that trusts the reply prompt, that a leave the device ignores, answering with the prompt of the configuration mode, fails at once from that reply.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(TrustingPlatforms))]
	public async Task ExitConfigModeAsync_WhenTheReplyStillShowsTheConfigurationMode_ThrowsWithoutAnotherEnter(string deviceType)
	{
		// Arrange
		TrustingDevice device = Device(deviceType);
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync(device);
		await using DeviceSession scope = session;
		_ = await session.EnterConfigModeAsync(null, Ct);
		_ = transport.On(device.Leave + "\n", device.Leave + "\r\n" + device.ConfigPrompt);
		int before = transport.Writes.Count;

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.Equal(["\n", device.Leave + "\n"], Writes(transport, before));
	}

	/// <summary>
	/// Verifies that a device that draws its old prompt again inside the quiet window of the reply fails the enter: the last prompt of the reply wins, not the first one.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(EnterEndsAtAPromptPlatforms))]
	public async Task EnterConfigModeAsync_WhenTheOldPromptIsDrawnAgainInsideTheQuietWindow_Throws(string deviceType)
	{
		// Arrange
		TrustingDevice device = Device(deviceType);
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync(device);
		await using DeviceSession scope = session;
		_ = transport.On(device.Enter + "\n", [new ScriptChunk(device.Enter + "\r\n" + device.ConfigPrompt), new ScriptChunk("\r\n" + device.BasePrompt, _window / 2)]);

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnterConfigModeAsync(null, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
	}

	/// <summary>
	/// Verifies that a reply whose prompt of the configuration mode follows the old prompt inside the quiet window enters the mode from it, without an Enter after the command.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(EnterEndsAtAPromptPlatforms))]
	public async Task EnterConfigModeAsync_WhenTheNewPromptFollowsTheOldOneInsideTheQuietWindow_EntersTheMode(string deviceType)
	{
		// Arrange
		TrustingDevice device = Device(deviceType);
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync(device);
		await using DeviceSession scope = session;
		_ = transport.On(device.Enter + "\n", [new ScriptChunk(device.Enter + "\r\n" + device.BasePrompt), new ScriptChunk("\r\n" + device.ConfigPrompt, _window / 2)]);
		int before = transport.Writes.Count;

		// Act
		_ = await session.EnterConfigModeAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", device.Enter + "\n"], Writes(transport, before));
	}

	/// <summary>
	/// Verifies that a configuration set, whose reads settle for no time, does not take the mode from the reply to the command that enters the mode: a device that draws its old prompt again a
	/// moment after the prompt of the configuration mode fails the send before a line is written.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(EnterEndsAtAPromptPlatforms))]
	public async Task SendConfigAsync_WhenTheOldPromptIsDrawnAgainAfterTheReply_WritesNoLine(string deviceType)
	{
		// Arrange
		TrustingDevice device = Device(deviceType);
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync(device);
		await using DeviceSession scope = session;
		_ = transport.On(device.Enter + "\n", [new ScriptChunk(device.Enter + "\r\n" + device.ConfigPrompt), new ScriptChunk("\r\n" + device.BasePrompt, _window / 4)]);
		int before = transport.Writes.Count;

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(["description r39a"], null, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.DoesNotContain("description r39a\n", transport.Writes.Skip(before));
		Assert.Equal(0, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies, for every platform that trusts the reply prompt, that a configuration set reads the prompt back after the command that enters the mode and after the one that leaves it: its
	/// reads settle for no time, so the reply prompt is not trusted, and the Enter costs a round trip, not a quiet window.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(EnterEndsAtAPromptPlatforms))]
	public async Task SendConfigAsync_OnAPlatformThatTrustsTheReplyPrompt_ReadsThePromptBackAfterEachModeCommand(string deviceType)
	{
		// Arrange
		TrustingDevice device = Device(deviceType);
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync(device);
		await using DeviceSession scope = session;
		int before = transport.Writes.Count;
		TimeSpan start = _time.Elapsed;

		// Act
		_ = await session.SendConfigAsync(["description r39a"], null, Ct);

		// Assert
		Assert.Equal(["\n", device.Enter + "\n", "\n", "description r39a\n", "\n", device.Leave + "\n", "\n"], Writes(transport, before));
		Assert.Equal(TimeSpan.Zero, _time.Elapsed - start);
	}

	/// <summary>
	/// Verifies which platforms of the registry trust the prompt of a reply: those with a prompt of one line that shows the mode and a configuration that applies at once, and the one platform whose
	/// prompt is drawn whole with its context line. A platform with a candidate to discard or commit, a dialog prompt or an expected text that ends its replies reads the prompt again.
	/// </summary>
	[Fact]
	public void TrustsReplyPrompt_ByPlatform_IsSetOnlyOnThePlatformsWhoseReplyShowsTheMode()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		string[] trusting = [.. registry.DeviceTypes.Select(registry.Resolve).Select(static driver => driver.Platform).Where(static platform => platform.Prompt.TrustsReplyPrompt).Select(static platform => platform.Name).Distinct().Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["arista_eos", "cisco_ios", "cisco_nxos", "frr", "huawei", "nokia_srl"], trusting);
	}

	/// <summary>
	/// Verifies that every platform that trusts the prompt of a reply, other than the one that draws its context line with the prompt, applies its configuration at once: no candidate, no discard, no
	/// flag of uncommitted lines that a prompt read of its own would have to show.
	/// </summary>
	[Fact]
	public void TrustsReplyPrompt_OnAPlatformWithAOneLinePrompt_ComesWithAConfigurationThatAppliesAtOnce()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		PlatformDescriptor[] trusting = [.. registry.DeviceTypes.Select(registry.Resolve).Select(static driver => driver.Platform).Where(static platform => platform.Prompt.TrustsReplyPrompt && platform.Name != "nokia_srl")];

		// Assert
		Assert.NotEmpty(trusting);
		Assert.All(trusting, static platform =>
		{
			Assert.Equal(CommitModel.Immediate, platform.Commit.Model);
			Assert.Null(platform.Commit.DiscardCommand);
			Assert.Null(platform.Commit.DirtyPattern);
			Assert.Null(platform.Commit.CandidateDiffCommand);
		});
	}

	/// <summary>One platform that trusts the reply prompt, with a scripted device in the privileged mode and the prompts and commands of its configuration mode.</summary>
	/// <param name="DeviceType">The device type.</param>
	/// <param name="Attach">Creates the scripted device on a fake clock.</param>
	/// <param name="BasePrompt">The prompt of the privileged mode.</param>
	/// <param name="ConfigPrompt">The prompt of the configuration mode.</param>
	/// <param name="Enter">The command that enters the configuration mode.</param>
	/// <param name="Leave">The command that leaves it.</param>
	/// <param name="Logout">The logout command.</param>
	/// <param name="EnterEndsAtThePrompt">Whether the reply to the command that enters the mode is read up to a prompt (otherwise up to an expected text).</param>
	private sealed record TrustingDevice(
		string DeviceType,
		Func<ManualTimeProvider, ScriptedDeviceTransport> Attach,
		string BasePrompt,
		string ConfigPrompt,
		string Enter,
		string Leave,
		string Logout,
		bool EnterEndsAtThePrompt = true);
}
