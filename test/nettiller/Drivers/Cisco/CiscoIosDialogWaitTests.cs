// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the texts of the setup dialog of Cisco IOS that are answered and the texts that are not, and of how long the opening waits for the line that asks for the Enter key.
/// </summary>
/// <remarks>
/// The tests that read the base prompt that the session found are in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosDialogWaitTests
{
	private const string QUESTION_BODY = "Would you like to enter the initial configuration dialog? [yes/no]:";

	private const string GET_STARTED = "Press RETURN to get started";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that a text which only resembles the question is not answered, and that the opening then fails with a read timeout: the sentence in capitals, with round brackets, with text after the colon, and the
	/// questions about another dialog.
	/// </summary>
	/// <param name="question">The text the router prints for the first Enter key.</param>
	[Theory]
	[InlineData("WOULD YOU LIKE TO ENTER THE INITIAL CONFIGURATION DIALOG? [YES/NO]: ")]
	[InlineData("Would you like to enter the initial configuration dialog? (yes/no): ")]
	[InlineData("Would you like to enter the initial configuration dialog? [yes/no]: and then some text\r\n")]
	[InlineData("Would you like to enter the basic management setup? [yes/no]: ")]
	[InlineData("Would you like to terminate autoinstall? [yes]: ")]
	public async Task OpenAsync_WhenTheTextResemblesTheQuestionOnly_DoesNotAnswerAndFailsWithAReadTimeout(string question)
	{
		// Arrange
		ScriptedDeviceTransport transport = RouterWithDialog(question, afterAnswer: "no\r\nrouter#");

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => DescriptorDriver.OpenAsync(CiscoIosPlatform.Descriptor, transport, _time));

		// Assert
		Assert.DoesNotContain("no\n", transport.Writes);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, failure.FailureKind);
		Assert.True(failure.IsRetriable);
	}

	/// <summary>
	/// Verifies that a line which only resembles the one that waits for the Enter key is not answered, and that the opening then fails with a read timeout: another case, another key name, another sentence, a letter
	/// missing, or more text after it.
	/// </summary>
	/// <param name="line">The text the router prints after the answer to the question.</param>
	[Theory]
	[InlineData("Press RETURN to get started!\r\nmore text")]
	[InlineData("ress RETURN to get started!")]
	[InlineData("press return to get started!")]
	[InlineData("Press ENTER to get started!")]
	[InlineData("Press RETURN to continue.")]
	public async Task OpenAsync_WhenTheTextResemblesThePressReturnLineOnly_DoesNotPressReturnAndFailsWithAReadTimeout(string line)
	{
		// Arrange
		ScriptedDeviceTransport transport = RouterWithDialog(QUESTION_BODY + " ", afterAnswer: "no\r\n\r\n" + line);

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => DescriptorDriver.OpenAsync(CiscoIosPlatform.Descriptor, transport, _time));

		// Assert
		Assert.Equal(["\n", "no\n"], transport.Writes);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, failure.FailureKind);
	}

	/// <summary>
	/// Verifies that the line which waits for the Enter key may take up to twenty seconds after the answer to the question, counted from the answer, and that a longer wait fails the opening with a read timeout.
	/// </summary>
	/// <param name="seconds">How long after the answer the router prints the line.</param>
	/// <param name="succeeds">Whether the opening succeeds.</param>
	[Theory]
	[InlineData(19, true)]
	[InlineData(21, false)]
	public async Task OpenAsync_WhenThePressReturnLineIsLate_WaitsTwentySeconds(int seconds, bool succeeds)
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		int enters = 0;
		transport.Responder = write => write switch
		{
			"\n" when enters++ == 0 => [new ScriptChunk("\r\n" + QUESTION_BODY + " ")],
			"no\n" => [new ScriptChunk("no\r\n\r\n" + GET_STARTED + "!\r\n", TimeSpan.FromSeconds(seconds))],
			_ => null,
		};

		// Act
		Exception? failure = await Record.ExceptionAsync(async () =>
		{
			await using DeviceSession session = await DescriptorDriver.OpenAsync(CiscoIosPlatform.Descriptor, transport, _time);
		});

		// Assert
		Assert.Equal(succeeds, failure is null);
		Assert.True(failure is null || failure is DeviceReadTimeoutException);
	}

	/// <summary>
	/// Verifies that the wait for the first prompt is the same twenty seconds when no question comes before it.
	/// </summary>
	/// <param name="seconds">How long after the Enter key the router prints its prompt.</param>
	/// <param name="succeeds">Whether the opening succeeds.</param>
	[Theory]
	[InlineData(19, true)]
	[InlineData(21, false)]
	public async Task OpenAsync_WhenTheFirstPromptIsLate_WaitsTwentySeconds(int seconds, bool succeeds)
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		int enters = 0;
		transport.Responder = write => write == "\n" && enters++ == 0 ? [new ScriptChunk("\r\nrouter#", TimeSpan.FromSeconds(seconds))] : null;

		// Act
		Exception? failure = await Record.ExceptionAsync(async () =>
		{
			await using DeviceSession session = await DescriptorDriver.OpenAsync(CiscoIosPlatform.Descriptor, transport, _time);
		});

		// Assert
		Assert.Equal(succeeds, failure is null);
		Assert.True(failure is null || failure is DeviceReadTimeoutException);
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
