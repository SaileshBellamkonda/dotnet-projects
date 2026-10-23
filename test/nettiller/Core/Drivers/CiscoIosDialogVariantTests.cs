// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the texts of the setup dialog of Cisco IOS that are answered, which they check through the base prompt that the session found.
/// </summary>
/// <remarks>
/// The tests of the texts that are not answered and of the waits, which read nothing of the internals of the core, are in the test project of the Cisco package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosDialogVariantTests
{
	private const string QUESTION_BODY = "Would you like to enter the initial configuration dialog? [yes/no]:";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that the question is answered with no whatever follows it on white space: nothing, a space, a line break, and blank lines, and that the first letter of the sentence may have either case.
	/// </summary>
	/// <param name="question">The text the router prints for the first Enter key.</param>
	[Theory]
	[InlineData("Would you like to enter the initial configuration dialog? [yes/no]:")]
	[InlineData("Would you like to enter the initial configuration dialog? [yes/no]: ")]
	[InlineData("Would you like to enter the initial configuration dialog? [yes/no]:\r\n")]
	[InlineData("Would you like to enter the initial configuration dialog? [yes/no]:  \r\n\r\n")]
	[InlineData("would you like to enter the initial configuration dialog? [yes/no]: ")]
	public async Task OpenAsync_WhenTheQuestionEndsTheText_AnswersNo(string question)
	{
		// Arrange
		ScriptedDeviceTransport transport = RouterWithDialog(question, afterAnswer: "no\r\nrouter#");

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(CiscoDescriptors.Ios, transport, _time);

		// Assert
		Assert.Equal(["\n", "no\n", "terminal width 511\n", "terminal length 0\n", "\n"], transport.Writes);
		Assert.Equal("router", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the line which waits for the Enter key is answered with the Enter key whatever follows it on white space, with or without the closing mark, and that the router is then prepared as usual.
	/// </summary>
	/// <param name="line">The text the router prints after the answer to the question.</param>
	[Theory]
	[InlineData("Press RETURN to get started")]
	[InlineData("Press RETURN to get started!")]
	[InlineData("Press RETURN to get started.")]
	[InlineData("Press RETURN to get started!\r\n")]
	[InlineData("Press RETURN to get started!  \r\n\r\n\r\n")]
	public async Task OpenAsync_WhenThePressReturnLineEndsTheText_PressesReturn(string line)
	{
		// Arrange
		ScriptedDeviceTransport transport = RouterWithDialog(QUESTION_BODY + " ", afterAnswer: "no\r\n\r\n" + line);

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(CiscoDescriptors.Ios, transport, _time);

		// Assert
		Assert.Equal(["\n", "no\n", "\n", "terminal width 511\n", "terminal length 0\n", "\n"], transport.Writes);
		Assert.Equal("router", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the line which waits for the Enter key is optional: when the answer to the question brings the prompt, no further Enter key is written.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheAnswerBringsThePromptAtOnce_WritesNoFurtherEnter()
	{
		// Arrange
		ScriptedDeviceTransport transport = RouterWithDialog(QUESTION_BODY + " ", afterAnswer: "no\r\nrouter#");

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(CiscoDescriptors.Ios, transport, _time);

		// Assert
		Assert.Equal(["\n", "no\n", "terminal width 511\n", "terminal length 0\n", "\n"], transport.Writes);
		Assert.Equal("router", session.BasePrompt);
	}

	// A router whose first Enter key brings the text of the test and whose answer brings the text that follows.
	private ScriptedDeviceTransport RouterWithDialog(string question, string afterAnswer)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		int enters = 0;
		transport.Responder = write => write switch
		{
			"\n" when enters++ == 0 => [new ScriptChunk("\r\n" + question)],
			"no\n" => [new ScriptChunk(afterAnswer)],
			_ => null,
		};
		return transport;
	}
}
