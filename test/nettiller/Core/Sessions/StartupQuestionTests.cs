// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the questions a device asks before its first prompt: the descriptor data that answers them and the flow that reads the first prompt.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StartupQuestionTests
{
	private const string QUESTION = "\r\nRun the setup now? [yes/no]: ";

	private const string CONTINUE = "no\r\n\r\nPress RETURN to continue.\r\n\r\n";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static PlatformDescriptor Questioned()
	{
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		return ios with
		{
			Prompt = ios.Prompt with
			{
				StartupQuestions =
				[
					new StartupQuestion { Pattern = @"setup now\? \[yes/no\]:\s*\z", Answer = "no" },
					new StartupQuestion { Pattern = @"Press RETURN to continue\.?\s*\z", Answer = string.Empty },
				],
			},
		};
	}

	/// <summary>
	/// Verifies that a device which asks a question before its first prompt is answered, that the line which waits for the Enter key is answered with it, and that the session ends up prepared as on any other device.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheDeviceAsksQuestionsBeforeThePrompt_AnswersEachOnceInOrder()
	{
		// Arrange
		ScriptedDeviceTransport transport = AskingDevice();

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Questioned(), transport, _time);

		// Assert
		Assert.Equal(["\n", "no\n", "\n", "\n", "terminal width 511\n", "terminal length 0\n"], transport.Writes);
		Assert.Equal("router", session.BasePrompt);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a device which asks the same question again after the answer is not answered a second time: the session fails to find a prompt instead of repeating its answer.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheDeviceAsksTheQuestionAgain_AnswersItOnlyOnce()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		transport.Responder = static write => [new ScriptChunk(write is "\n" or "no\n" ? QUESTION : write)];

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => DescriptorDriver.OpenAsync(Questioned(), transport, _time));

		// Assert
		Assert.Single(transport.Writes, "no\n");
	}

	/// <summary>
	/// Verifies that text which only quotes the question, and goes on, is not answered: the question is the last thing the device printed or it is not a question.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenABannerQuotesTheQuestionAndGoesOn_DoesNotAnswerIt()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		transport.On("\n", "Run the setup now? [yes/no]: is what a new device asks.\r\nrouter#");

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Questioned(), transport, _time);

		// Assert
		Assert.DoesNotContain("no\n", transport.Writes);
		Assert.Equal("router", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that only the read before the first prompt answers a question: a command whose reply ends in the same words is not answered once the session is open.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheReplyEndsInTheQuestion_DoesNotAnswerIt()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Questioned(), transport, _time);
		transport.On("show note\n", "show note\r\n" + QUESTION);

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync("show note", new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(2) }, Ct));

		// Assert
		Assert.DoesNotContain("no\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a platform without startup questions reads the first prompt as before: no answer is ever typed.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithoutStartupQuestions_TypesNoAnswer()
	{
		// Arrange
		ScriptedDeviceTransport transport = AskingDevice();

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), transport, _time));

		// Assert
		Assert.DoesNotContain("no\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that an answer which is empty types the Enter key.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithAQuestionWhoseAnswerIsEmpty_TypesTheEnterKey()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		int enters = 0;
		transport.Responder = write => write == "\n" && enters++ == 0 ? [new ScriptChunk("Press any key to continue ")] : null;
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		PlatformDescriptor descriptor = ios with
		{
			Prompt = ios.Prompt with { StartupQuestions = [new StartupQuestion { Pattern = @"Press any key to continue\s*\z", Answer = string.Empty }] },
		};

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, transport, _time);

		// Assert
		Assert.Equal(["\n", "\n", "\n", "terminal width 511\n", "terminal length 0\n"], transport.Writes);
		Assert.Equal("router", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a description with questions validates clean.
	/// </summary>
	[Fact]
	public void Validate_WithAnchoredQuestions_FindsNoProblem()
	{
		// Arrange
		PlatformDescriptor descriptor = Questioned();

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the validator names a question whose pattern is not anchored, whose answer is missing, or that holds a line break, and a null question.
	/// </summary>
	[Fact]
	public void Validate_WithBadStartupQuestions_NamesEachProblem()
	{
		// Arrange
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		PlatformDescriptor bad = ios with
		{
			Prompt = ios.Prompt with
			{
				StartupQuestions =
				[
					new StartupQuestion { Pattern = "the setup", Answer = "no" },
					new StartupQuestion { Pattern = @"question\s*\z", Answer = null! },
					new StartupQuestion { Pattern = @"question\s*\z", Answer = "no\nreload" },
					null!,
				],
			},
		};

		// Act
		IReadOnlyList<PlatformViolation> violations = bad.Validate();

		// Assert
		string[] paths = [.. violations.Select(static violation => violation.Path)];
		Assert.Contains(paths, static path => path.EndsWith("StartupQuestions[0].Pattern", StringComparison.Ordinal));
		Assert.Contains(paths, static path => path.EndsWith("StartupQuestions[1].Answer", StringComparison.Ordinal));
		Assert.Contains(paths, static path => path.EndsWith("StartupQuestions[2].Answer", StringComparison.Ordinal));
		Assert.Contains(paths, static path => path.EndsWith("StartupQuestions[3]", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the list of questions is copied when it is assigned, so a later change of the source list does not change the description.
	/// </summary>
	[Fact]
	public void StartupQuestions_AreCopiedWhenAssigned()
	{
		// Arrange
		List<StartupQuestion> source = [new StartupQuestion { Pattern = @"go\s*\z", Answer = "yes" }];
		PromptSpec prompt = new() { StartupQuestions = source };

		// Act
		source.Clear();

		// Assert
		Assert.Single(prompt.StartupQuestions);
	}

	// A device that asks before it shows a prompt: the first Enter brings the question, the answer brings the line that waits for the Enter key, and the Enter key brings the prompt.
	private ScriptedDeviceTransport AskingDevice()
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		int enters = 0;
		transport.Responder = write => write switch
		{
			"\n" when enters++ == 0 => [new ScriptChunk(QUESTION)],
			"no\n" => [new ScriptChunk(CONTINUE)],
			_ => null,
		};
		return transport;
	}
}
