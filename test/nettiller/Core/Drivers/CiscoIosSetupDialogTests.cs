// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the setup dialog of a Cisco IOS router that has no configuration, on scripted devices.
/// </summary>
/// <remarks>
/// The test of the description, which reads nothing of the internals of the core, is in the test project of the Cisco package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosSetupDialogTests
{
	private const string DIALOG = "\r\n         --- System Configuration Dialog ---\r\n\r\nWould you like to enter the initial configuration dialog? [yes/no]: ";

	private const string PRESS_RETURN = "no\r\n\r\nPress RETURN to get started!\r\n\r\n\r\n";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that a router that offers its setup dialog is answered with no, then with the Enter key to the line that waits for it, and that the session ends up prepared as on a configured router.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheRouterOffersTheSetupDialog_AnswersNoAndPressesReturn()
	{
		// Arrange
		ScriptedDeviceTransport transport = FactoryDefaultRouter();

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(CiscoDescriptors.Ios, transport, _time);

		// Assert
		Assert.Equal(["\n", "no\n", "\n", "terminal width 511\n", "terminal length 0\n", "\n"], transport.Writes);
		Assert.Equal("router", session.BasePrompt);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a banner which quotes the question and goes on is not answered.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenABannerQuotesTheSetupQuestionAndGoesOn_DoesNotAnswerIt()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		transport.On("\n", "Would you like to enter the initial configuration dialog? [yes/no]: is what a new router asks.\r\nrouter#");

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(CiscoDescriptors.Ios, transport, _time);

		// Assert
		Assert.DoesNotContain("no\n", transport.Writes);
		Assert.Equal("router", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a router which is already configured is opened without any answer.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheRouterIsConfigured_TypesNoAnswer()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(CiscoDescriptors.Ios, transport, _time);

		// Assert
		Assert.Equal(["\n", "terminal width 511\n", "terminal length 0\n", "\n"], transport.Writes);
		Assert.Equal("router", session.BasePrompt);
	}

	// A router that has no configuration: the first Enter brings the setup dialog, the answer brings the line that waits for the Enter key, and the Enter key brings the prompt.
	private ScriptedDeviceTransport FactoryDefaultRouter()
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		int enters = 0;
		transport.Responder = write => write switch
		{
			"\n" when enters++ == 0 => [new ScriptChunk(DIALOG)],
			"no\n" => [new ScriptChunk(PRESS_RETURN)],
			_ => null,
		};
		return transport;
	}
}
