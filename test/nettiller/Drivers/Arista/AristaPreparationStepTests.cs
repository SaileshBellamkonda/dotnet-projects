// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// Tests of how the two setup steps of an EOS session are read and judged.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AristaPreparationStepTests
{
	private const string WIDTH_WRITE = "terminal width 511\n";

	private const string PAGING_WRITE = "terminal length 0\n";

	private const string PROMPT = "switch#";

	private const string WIDTH_REPLY = "terminal width 511\r\nWidth set to 511 columns.\r\n" + PROMPT;

	private const string PAGING_REPLY = "terminal length 0\r\nPagination disabled.\r\n" + PROMPT;

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that the open writes the paging command before the width command and waits no longer than the four quiet windows of the preparation.
	/// </summary>
	[Fact]
	public async Task OpenAsync_OnADeviceThatAnswersAtOnce_TurnsPagingOffThenSetsTheWidth()
	{
		// Arrange
		ScriptedDeviceTransport transport = Device(WIDTH_REPLY, PAGING_REPLY);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Assert
		Assert.Equal(["\n", PAGING_WRITE, WIDTH_WRITE, "\n"], transport.Writes.Take(4));
		Assert.True(_time.Elapsed <= TimeSpan.FromMilliseconds(800), $"Opening waited {_time.Elapsed}.");
	}

	/// <summary>
	/// Verifies that neither step waits for a message: a reply that is the echo and the prompt, or holds another text, opens at once.
	/// </summary>
	/// <param name="paging">The text the device prints for the paging command.</param>
	/// <param name="width">The text the device prints for the width command.</param>
	[Theory]
	[InlineData("", "")]
	[InlineData("pagination disabled.\r\n", "Width set to 511 columns.\r\n")]
	[InlineData("% Invalid input\r\n", "% Invalid input\r\n")]
	public async Task OpenAsync_WhateverTheRepliesSay_OpensAtOnce(string paging, string width)
	{
		// Arrange
		ScriptedDeviceTransport transport = Device("terminal width 511\r\n" + width + PROMPT, "terminal length 0\r\n" + paging + PROMPT);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Assert
		Assert.True(_time.Elapsed <= TimeSpan.FromMilliseconds(800), $"Opening waited {_time.Elapsed}.");
	}

	/// <summary>
	/// Verifies that both steps are ordinary steps of the description: the echo is verified, no text is expected, and neither is optional or has a time of its own.
	/// </summary>
	[Fact]
	public void Setup_OfThePlatform_HoldsTwoOrdinarySteps()
	{
		// Arrange
		IReadOnlyList<SetupStep> setup = AristaPlatform.Descriptor.Setup;

		// Act / Assert
		Assert.Equal([SetupStepRole.Paging, SetupStepRole.Width], setup.Select(static step => step.Role));
		Assert.All(setup, static step =>
		{
			Assert.True(step.VerifyEcho);
			Assert.Null(step.Expect);
			Assert.False(step.Optional);
			Assert.Null(step.Timeout);
		});
	}

	/// <summary>
	/// Verifies that a step whose reply holds no echo, or no prompt, fails the open after the preparation time.
	/// </summary>
	/// <param name="pagingReply">What the device prints for the paging command.</param>
	/// <param name="widthReply">What the device prints for the width command.</param>
	[Theory]
	[InlineData(PROMPT, WIDTH_REPLY)]
	[InlineData("terminal length 0\r\n", WIDTH_REPLY)]
	[InlineData(PAGING_REPLY, PROMPT)]
	[InlineData(PAGING_REPLY, "terminal width 511\r\n")]
	public async Task OpenAsync_WhenAStepIsNotAnswered_FailsWithAReadTimeout(string pagingReply, string widthReply)
	{
		// Arrange
		ScriptedDeviceTransport transport = Device(widthReply, pagingReply);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("arista_eos", transport, _time);

		// Assert
		_ = await Assert.ThrowsAnyAsync<DeviceReadTimeoutException>(() => open);
		Assert.InRange(_time.Elapsed, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(21));
	}

	/// <summary>
	/// Verifies that escape sequences in the replies to the setup commands and to a command do not disturb matching and do not reach the caller.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_TerminalDrawsEscapeSequences_ReturnsCleanOutput()
	{
		// Arrange
		ScriptedDeviceTransport transport = Device(
			"terminal width 511\r\n\u001b[1mWidth set to\u001b[0m 511 columns.\r\n" + PROMPT,
			"terminal \u001b[Klength 0\r\nPagination \u001b[1mdisabled.\u001b[0m\r\n\u001b[?2004h" + PROMPT);
		_ = transport.On("show clock\n", "show clock\r\n\u001b[K12:00\u001b[0m\r\n\u001b[?2004h" + PROMPT);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", cancellationToken: Ct);

		// Assert
		Assert.Equal("12:00", result.Output.TrimEnd());
	}

	/// <summary>
	/// Verifies which texts end the read of the reply to the width command of the shared pieces: a prompt on a line after the command, however the echo is drawn.
	/// </summary>
	[Theory]
	[InlineData("terminal width 511\nswitch#", true)]
	[InlineData("terminal width 511\nswitch> ", true)]
	[InlineData("terminal wid\nth 511\nswitch#", true)]
	[InlineData("terminal wid$\nswitch#", true)]
	[InlineData("switch#", false)]
	[InlineData("switch#terminal width 511", false)]
	[InlineData("terminal wid\nth 511", false)]
	[InlineData("terminal width 511\n", false)]
	public void Width_Expect_EndsAtAPromptOnALaterLine(string text, bool ends)
	{
		// Arrange
		string? expect = ClassicCliPieces.Width.Expect;

		// Act
		Assert.NotNull(expect);
		bool matched = Regex.IsMatch(text, expect, ClassicCliPieces.Width.ExpectOptions, TimeSpan.FromSeconds(1));

		// Assert
		Assert.False(ClassicCliPieces.Width.VerifyEcho);
		Assert.Equal(ends, matched);
	}

	private ScriptedDeviceTransport Device(string widthReply, string pagingReply)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, PROMPT);
		return transport.On(WIDTH_WRITE, widthReply).On(PAGING_WRITE, pagingReply);
	}
}
