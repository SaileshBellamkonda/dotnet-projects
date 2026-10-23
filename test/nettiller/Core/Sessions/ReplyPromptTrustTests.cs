// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="PromptSpec.TrustsReplyPrompt"/>: a platform whose prompt shows the mode and the flag of uncommitted lines is not asked again after a mode command or a discard, and one that does
/// not trust its prompt reads it back with an Enter of its own.
/// </summary>
/// <remarks>
/// The device is the SR Linux script, because its prompt is drawn whole (a context line, then the prompt line) and carries both facts. The descriptor is that of the platform, with and without the flag.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReplyPromptTrustTests
{
	private const string STAGED_LINE = "set / interface ethernet-1/1 admin-state disable";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static PlatformDescriptor Descriptor(bool trusts)
	{
		Assert.True(AllDrivers.Registry.TryGetPlatform("nokia_srl", out PlatformDescriptor? platform), "The driver registry holds no platform for nokia_srl.");
		return platform with { Prompt = platform.Prompt with { TrustsReplyPrompt = trusts } };
	}

	/// <summary>
	/// Verifies that a platform that trusts the prompt of a reply writes only the mode commands, each preceded by the one Enter that asks where the session is.
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_WhenThePlatformTrustsTheReplyPrompt_WritesNoEnterAfterAModeCommand()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Descriptor(trusts: true), transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await session.EnterConfigModeAsync(null, Ct);
		_ = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(["\n", "enter candidate private\n", "\n", "enter running\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that a platform that does not trust its prompt reads it back after each mode command, so the mode it acts on is the one the device shows now.
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_WhenThePlatformDoesNotTrustTheReplyPrompt_ReadsThePromptBackAfterEachModeCommand()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Descriptor(trusts: false), transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await session.EnterConfigModeAsync(null, Ct);
		_ = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(["\n", "enter candidate private\n", "\n", "\n", "enter running\n", "\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that a mode command the device ignores still fails when the platform trusts the reply prompt: the mode is the one the reply shows, not the one the command asked for.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenTheDeviceStaysInRunningMode_ThrowsDeviceModeException()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Descriptor(trusts: true), transport, _time);
		_ = transport.On("enter candidate private\n", "enter candidate private\r\nError: not allowed\r\n\r\n--{ running }--[  ]--\r\nA:admin@n1# ");

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnterConfigModeAsync(null, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
	}

	/// <summary>
	/// Verifies that a leave the device ignores fails the same way: the reply prompt still shows the candidate.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheDeviceStaysInTheCandidate_ThrowsDeviceModeException()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Descriptor(trusts: true), transport, _time);
		_ = await session.EnterConfigModeAsync(null, Ct);
		_ = transport.On("enter running\n", "enter running\r\n\r\n--{ candidate private private-admin }--[  ]--\r\nA:admin@n1# ");

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
	}

	/// <summary>
	/// Verifies that the discard before leaving is judged from the prompt of its own reply when the platform trusts it, and read back with an Enter when it does not.
	/// </summary>
	/// <param name="trusts">Whether the platform trusts the reply prompt.</param>
	/// <param name="expected">The writes after the lines were staged.</param>
	[Theory]
	[InlineData(true, (string[])["\n", "discard stay\n", "enter running\n"])]
	[InlineData(false, (string[])["\n", "discard stay\n", "\n", "enter running\n", "\n"])]
	public async Task ExitConfigModeAsync_WithUncommittedLines_JudgesTheDiscardAsThePlatformSays(bool trusts, string[] expected)
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Descriptor(trusts), transport, _time);
		_ = await session.SendConfigAsync([STAGED_LINE], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesBeforeExit = transport.Writes.Count;

		// Act
		_ = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(expected, transport.Writes.Skip(writesBeforeExit));
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that a discard the device does not carry out (the flag stays in the reply prompt) is refused when the platform trusts the reply prompt, and that nothing is written after it.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheReplyToTheDiscardStillShowsTheFlag_ThrowsBeforeLeavingTheMode()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Descriptor(trusts: true), transport, _time);
		_ = await session.SendConfigAsync([STAGED_LINE], new ConfigOptions { ExitConfigMode = false }, Ct);
		_ = transport.On("discard stay\n", "discard stay\r\nError: nothing was discarded\r\n\r\n--{ * candidate private private-admin }--[  ]--\r\nA:admin@n1# ");

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.DoesNotContain("enter running\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that the lines of a commit the device refused are discarded straight away when the platform trusts the reply prompt: the reply to the commit showed the candidate, so no Enter asks again.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceRefusesTheCommit_DiscardsWithoutAskingForThePromptFirst()
	{
		// Arrange
		NokiaSrlScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Descriptor(trusts: true), transport, _time);
		_ = await session.SendConfigAsync([STAGED_LINE], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesBeforeCommit = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal(["\n", "commit stay\n", "discard stay\n"], transport.Writes.Skip(writesBeforeCommit));
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that the close of a session in a dirty candidate asks for the prompt once, then discards and leaves, when the platform trusts the reply prompt.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InADirtyCandidate_ReadsThePromptOnceBeforeDiscarding()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await DescriptorDriver.OpenAsync(Descriptor(trusts: true), transport, _time);
		_ = await session.SendConfigAsync([STAGED_LINE], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "discard stay\n", "enter running\n", "quit\n"], transport.Writes.Skip(writesBeforeDispose));
	}
}
