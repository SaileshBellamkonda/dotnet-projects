// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of saving the configuration on IOS and NX-OS, and of the IOS line rejection that carries no error word.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoSaveFlowTests
{
	private const string IOS_SAVE = "write memory";

	private const string NXOS_SAVE = "copy running-config startup-config";

	private const string HINT = "% Type \"show ip ?\" for a list of subcommands";

	private static readonly ConfigOptions _saveOnly = new() { SaveAfter = true, EnterConfigMode = false, ExitConfigMode = false };

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a save from user mode enables first, reads the prompt, and then writes the save command in privileged mode.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", IOS_SAVE)]
	[InlineData("cisco_nxos", NXOS_SAVE)]
	public async Task Save_FromUserMode_EnablesThenReadsThePromptThenSaves(string deviceType, string command)
	{
		// Arrange
		CiscoCliStub device = new(_time, privileged: false);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, device.Transport, _time);
		int opened = device.Transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync([], _saveOnly, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Equal(["\n", "enable\n", TestSessions.SECRET + "\n"], device.Transport.Writes.Skip(opened).Take(3));
		Assert.Equal(["\n", command + "\n"], device.Transport.Writes.TakeLast(2));
	}

	/// <summary>
	/// Verifies that the save follows the command that leaves configuration mode.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", IOS_SAVE)]
	[InlineData("cisco_nxos", NXOS_SAVE)]
	public async Task Save_AfterConfiguration_RunsOnceTheModeIsLeft(string deviceType, string command)
	{
		// Arrange
		CiscoCliStub device = new(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, device.Transport, _time);

		// Act
		await session.SendConfigAsync(["hostname x"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		List<string> writes = [.. device.Transport.Writes];
		int left = writes.IndexOf("end\n");
		Assert.True(left >= 0);
		Assert.True(writes.IndexOf(command + "\n") > left);
	}

	/// <summary>
	/// Verifies that a save the write gate refuses writes nothing at all.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_nxos")]
	public async Task Save_RefusedByTheWriteGate_WritesNothing(string deviceType)
	{
		// Arrange
		CiscoCliStub device = new(_time, privileged: false);
		SaveRefusingGate gate = new();
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, TestSessions.Options(deviceType, _time, writeGate: gate));
		int opened = device.Transport.Writes.Count;

		// Act
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync([], _saveOnly, Ct));

		// Assert
		Assert.Contains(WriteKind.Save, gate.Asked);
		Assert.Equal(opened, device.Transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a rejected save command and a save the device could not write are failures.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", IOS_SAVE, "% Invalid input detected at '^' marker.")]
	[InlineData("cisco_ios", IOS_SAVE, "%Error opening nvram:/startup-config (Permission denied)")]
	[InlineData("cisco_nxos", NXOS_SAVE, "% Invalid command at '^' marker.")]
	[InlineData("cisco_nxos", NXOS_SAVE, "%Error opening nvram:/startup-config (Permission denied)")]
	public async Task Save_AnsweredWithAnError_Fails(string deviceType, string command, string reply)
	{
		// Arrange
		CiscoCliStub device = new(_time);
		device.Replies[command] = reply + "\r\n";
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, device.Transport, _time);

		// Act and assert
		await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([], _saveOnly, Ct));
	}

	/// <summary>
	/// Verifies the replies without an error that succeed.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", IOS_SAVE, "")]
	[InlineData("cisco_ios", IOS_SAVE, "Building configuration...\r\n[OK]\r\n")]
	[InlineData("cisco_nxos", NXOS_SAVE, "[########################################] 100%\r\nCopy complete.\r\n")]
	public async Task Save_AnsweredWithoutAnError_Succeeds(string deviceType, string command, string reply)
	{
		// Arrange
		CiscoCliStub device = new(_time);
		device.Replies[command] = reply;
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, device.Transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync([], _saveOnly, Ct);

		// Assert
		Assert.True(result.Saved);
	}

	/// <summary>
	/// Verifies that IOS rejects a line answered by the hint for a list of subcommands and hands the wording to the caller.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_IosAnswersWithTheSubcommandHint_RejectsTheLine()
	{
		// Arrange
		CiscoCliStub device = new(_time);
		device.Replies["show ip"] = HINT + "\r\n";
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", device.Transport, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["show ip"], cancellationToken: Ct));

		// Assert
		Assert.Equal(HINT, failure.MatchedError);
	}

	/// <summary>
	/// Verifies that the words of the hint inside a line are not a rejection.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_IosPrintsTheHintInsideALine_AcceptsTheLine()
	{
		// Arrange
		CiscoCliStub device = new(_time);
		device.Replies["show ip"] = "Note: " + HINT + "\r\n";
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", device.Transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["show ip"], cancellationToken: Ct);

		// Assert
		Assert.False(result.ErrorDetected);
	}

	private sealed class SaveRefusingGate : ISessionWriteGate
	{
		internal List<WriteKind> Asked { get; } = [];

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			Asked.AddRange(request.Writes.Select(static write => write.Kind));
			bool saves = request.Writes.Any(static write => write.Kind == WriteKind.Save);
			return ValueTask.FromResult(new CommandPolicyDecision
			{
				Allowed = !saves,
				ReasonCode = saves ? CommandPolicyDecision.DENIED_CODE : CommandPolicyDecision.ALLOWED_CODE,
			});
		}
	}
}
