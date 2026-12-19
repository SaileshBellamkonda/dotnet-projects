// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what ends the reads of mode commands, of the refusal to leave the configuration mode, of the count of configuration lines, and of failures after a confirmed commit.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ModeReplyTests
{
	private const string CONFIG_PROMPT = "router(config)#";

	private const string PRIVILEGED_PROMPT = "router#";

	// Long enough that the backtracking engine cannot finish within its match timeout.
	private static readonly string _trap = new string('x', 40) + '!';

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that the expected reply of the command that enters the mode is the only thing that ends its read: a prompt without it does not.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenAPromptComesWithoutTheExpectedReply_EndsAsAReadTimeout()
	{
		// Arrange
		PlatformDescriptor cisco = VendorDescriptors.CiscoIos();
		PlatformDescriptor descriptor = cisco with { Config = cisco.Config! with { EnterExpect = "Entering configuration mode" } };
		ScriptedDeviceTransport transport = Device();
		_ = transport.On("configure terminal\n", "configure terminal\r\n" + CONFIG_PROMPT);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, transport, _time);

		// Act and assert
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.EnterConfigModeAsync(cancellationToken: Ct));
	}

	/// <summary>
	/// Verifies that the expected reply of the command that leaves the mode is the only thing that ends its read, on a platform that trusts the prompt of a reply too.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenAPromptComesWithoutTheExpectedReply_EndsAsAReadTimeout()
	{
		// Arrange
		PlatformDescriptor cisco = VendorDescriptors.CiscoIos();
		PlatformDescriptor descriptor = cisco with
		{
			Prompt = cisco.Prompt with { TrustsReplyPrompt = true },
			Config = cisco.Config! with { ExitExpect = "Leaving configuration mode" },
		};
		ScriptedDeviceTransport transport = Device();
		transport.Responder = write => Enter(transport, write, "configure terminal\n", CONFIG_PROMPT);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, transport, _time);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		_ = transport.On("end\n", "end\r\n" + PRIVILEGED_PROMPT);

		// Act and assert
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.ExitConfigModeAsync(Ct));
	}

	/// <summary>
	/// Verifies that an empty answer to a refusal to leave the mode is no answer: the exit fails and nothing more is written.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenRefusedAndTheAnswerIsEmpty_FailsAndWritesNothingMore()
	{
		// Arrange
		PlatformDescriptor cisco = VendorDescriptors.CiscoIos();
		PlatformDescriptor descriptor = cisco with { Config = cisco.Config! with { ExitRefusalPattern = "Cannot leave", ExitRefusalCommand = string.Empty } };
		ScriptedDeviceTransport transport = Device();
		transport.Responder = write => Enter(transport, write, "configure terminal\n", CONFIG_PROMPT);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, transport, _time);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		_ = transport.On("end\n", "end\r\nCannot leave: pending changes\r\n" + CONFIG_PROMPT);
		int before = transport.Writes.Count;

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, failure.Kind);
		Assert.Equal("The device refused to leave configuration mode and no command to answer the refusal is known.", failure.Message);
		Assert.Equal(["\n", "end\n"], transport.Writes.Skip(before));
	}

	/// <summary>
	/// Verifies that a line whose write fails is not counted as sent.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheWriteOfALineFails_DoesNotCountIt()
	{
		// Arrange
		ScriptedDeviceTransport transport = Device();
		transport.Responder = write =>
		{
			if (write != "hostname a\n")
			{
				return null;
			}

			transport.Close();
			return [new ScriptChunk("hostname a\r\n" + PRIVILEGED_PROMPT)];
		};
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), transport, _time);
		ConfigOptions options = new() { EnterConfigMode = false, ExitConfigMode = false, VerifyCommandEcho = false };

		// Act
		_ = await Assert.ThrowsAnyAsync<Exception>(() => session.SendConfigAsync(["hostname a", "hostname b"], options, Ct));

		// Assert
		Assert.Equal(1, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a platform expression that runs out of match time while the output of a committed send is prepared gives the unknown-outcome failure of a confirmed commit.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenAnExpressionTimesOutAfterTheCommit_ReportsTheCommitAsConfirmed()
	{
		// Arrange
		PlatformDescriptor vyos = VendorDescriptors.Vyos();
		PlatformDescriptor descriptor = vyos with { Prompt = vyos.Prompt with { ContextLinePattern = "^(?=x)(x+x+)+$", ContextLinePatternOptions = RegexOptions.None } };
		ScriptedDeviceTransport transport = Device("vyos@edge$ ");
		transport.Responder = write =>
		{
			switch (write)
			{
				case "configure\n":
					transport.Prompt = "vyos@edge# ";
					return [new ScriptChunk("configure\r\n[edit]\r\nvyos@edge# ")];
				case "exit\n":
					transport.Prompt = "vyos@edge$ ";
					return [new ScriptChunk("exit\r\n" + _trap + "\r\nvyos@edge$ ")];
				default:
					return null;
			}
		};
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, transport, _time);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => session.SendConfigAsync(["set system host-name a"], new ConfigOptions { VerifyCommandEcho = false, CommitAfter = true, StripPrompt = true }, Ct));

		// Assert
		Assert.True(failure.CommitConfirmed);
		DeviceReadException inner = Assert.IsType<DeviceReadException>(failure.InnerException);
		_ = Assert.IsType<RegexMatchTimeoutException>(inner.InnerException);
	}

	/// <summary>
	/// Verifies that a sudo lecture with indented <c>#</c> lines that arrives in pieces does not count as the privileged prompt, and that the whole send writes what it has to and no more.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithASplitSudoLecture_TypesTheSecretAndWritesOnlyTheFlow()
	{
		// Arrange
		LinuxShellScript shell = new(sudoPassword: TestSessions.SECRET, sudoLecture: true, splitLecture: true);
		shell.Outputs["id -u"] = ["0"];
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int before = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["id -u"], new ConfigOptions { ErrorPattern = string.Empty }, Ct);

		// Assert
		Assert.Equal(["\n", "sudo -s\n", TestSessions.SECRET + "\n", "\n", "\n", "id -u\n", "\n", "exit\n", "\n", "\n"], transport.Writes.Skip(before));
		Assert.Empty(shell.TypedAhead);
		Assert.Contains("0", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a wrong secret behind a split sudo lecture is a refusal of the mode and not a read timeout.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WithAWrongSecretBehindASplitLecture_FailsAsARefusal()
	{
		// Arrange
		LinuxShellScript shell = new(sudoPassword: "another", sudoLecture: true, splitLecture: true);
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Enable, failure.Kind);
		Assert.Empty(shell.TypedAhead);
	}

	private static List<ScriptChunk>? Enter(ScriptedDeviceTransport transport, string write, string command, string prompt)
	{
		if (write != command)
		{
			return null;
		}

		transport.Prompt = prompt;
		return [new ScriptChunk(command.TrimEnd('\n') + "\r\n" + prompt)];
	}

	private ScriptedDeviceTransport Device(string prompt = PRIVILEGED_PROMPT)
	{
		ScriptedDeviceTransport transport = new(_time, prompt);
		_ = transport.Emit(prompt);
		return transport;
	}
}
