// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the edges of the Huawei session that need the internals of the core: the replies to the paging command, the shapes of the prompt and the base prompt each one gives, the wordings of the save question and
/// how long a save may take.
/// </summary>
/// <remarks>
/// The replies of the device are the scripted ones (<see cref="HuaweiScript"/>) with the text under test put in their place, with its echo and the prompt, so a failure is a verdict on
/// the text and never a read timeout of the harness. The failures of the session that read nothing of the core's internals are in the test project of the driver package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HuaweiSessionEdgeTests
{
	private const string USER_PROMPT = "<HUAWEI>";

	private const string PAGING = "screen-length 0 temporary";

	private const string DEFAULT_CONFIRMATION = "Continue? [Y/N]:";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Paging

	/// <summary>
	/// Verifies that an error or an informational reply to the paging command does not stop the open.
	/// </summary>
	/// <param name="reply">The line the device prints after the echo.</param>
	[Theory]
	[InlineData("Error: Unrecognized command found at '^' position.")]
	[InlineData("Info: The configuration takes effect on the current user terminal interface only.")]
	public async Task OpenAsync_WhenThePagingReplyIsAnErrorOrInfoLine_StillOpens(string reply)
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(PAGING + "\n", PAGING + "\r\n" + reply + "\r\n" + USER_PROMPT);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);

		// Assert
		Assert.Contains(PAGING + "\n", transport.Writes);
		Assert.Equal("HUAWEI", session.BasePrompt);
	}

	#endregion

	#region Prompt shapes

	/// <summary>
	/// Verifies the base prompt of each shape of the prompt in the user view or the system view: the hot-standby prefix, the state mark and the brackets are not part of it, and the name
	/// may hold letters, digits, hyphens, underscores, dots and blanks.
	/// </summary>
	/// <param name="prompt">The prompt the device prints.</param>
	/// <param name="expected">The base prompt.</param>
	[Theory]
	[InlineData("<~HUAWEI>", "HUAWEI")]
	[InlineData("<*HUAWEI>", "HUAWEI")]
	[InlineData("[~HUAWEI]", "HUAWEI")]
	[InlineData("HRP_M[*HUAWEI]", "HUAWEI")]
	[InlineData("HRP_S<HUAWEI>", "HUAWEI")]
	[InlineData("<CE-6850_SW01>", "CE-6850_SW01")]
	[InlineData("<sw.example>", "sw.example")]
	[InlineData("<HUA WEI>", "HUA WEI")]
	public async Task OpenAsync_WithAPromptShape_DerivesTheBasePrompt(string prompt, string expected)
	{
		// Arrange
		ScriptedDeviceTransport transport = AttachWithPrompt(new HuaweiScript(), prompt);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);

		// Assert
		Assert.Equal(expected, session.BasePrompt);
	}

	/// <summary>
	/// Verifies the base prompt when the very first prompt of the session is already in a sub-view: the whole text between the brackets, view suffix included, is the base prompt, so the device name alone is not
	/// taken from it. The behaviour is recorded deliberately, not endorsed: the base prompt of such a session differs from the one of a session that is opened in the user view.
	/// </summary>
	/// <param name="prompt">The prompt the device prints.</param>
	/// <param name="expected">The base prompt.</param>
	[Theory]
	[InlineData("[HUAWEI-GigabitEthernet0/0/1]", "HUAWEI-GigabitEthernet0/0/1")]
	[InlineData("[~HUAWEI-bgp]", "HUAWEI-bgp")]
	[InlineData("HRP_S[*HUAWEI-ospf-1]", "HUAWEI-ospf-1")]
	public async Task OpenAsync_WhenTheFirstPromptIsInASubView_TakesTheWholeBracketTextAsTheBasePrompt(string prompt, string expected)
	{
		// Arrange
		ScriptedDeviceTransport transport = AttachWithPrompt(new HuaweiScript(), prompt);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);

		// Assert
		Assert.Equal(expected, session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a prompt in brackets means configuration mode, whatever the view, and a prompt in angle brackets means the user view.
	/// </summary>
	/// <param name="prompt">The prompt the device prints.</param>
	/// <param name="inConfig">Whether the prompt means configuration mode.</param>
	[Theory]
	[InlineData("<HUAWEI>", false)]
	[InlineData("<~HUAWEI>", false)]
	[InlineData("[HUAWEI]", true)]
	[InlineData("[*HUAWEI]", true)]
	[InlineData("[HUAWEI-GigabitEthernet0/0/1]", true)]
	[InlineData("HRP_S[~HUAWEI-bgp]", true)]
	public async Task IsInConfigModeAsync_WithAPromptShape_ReportsTheMode(string prompt, bool inConfig)
	{
		// Arrange
		ScriptedDeviceTransport transport = AttachWithPrompt(new HuaweiScript(), prompt);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);

		// Act
		bool actual = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.Equal(inConfig, actual);
	}

	#endregion

	#region Save

	/// <summary>
	/// Verifies the wordings of the save question that are answered: a line that ends in a yes/no choice, in the forms the releases print, whatever the words in front of it.
	/// </summary>
	/// <param name="question">The text of the question that replaces the default.</param>
	[Theory]
	[InlineData("Continue? (y/n)[n]:")]
	[InlineData("Continue? [y/n]:")]
	[InlineData("Continue? [Y/N]")]
	[InlineData("continue?[Y/N]:")]
	[InlineData("Are you sure to continue?[Y/N]")]
	[InlineData("Continue [Y/N]:")]
	[InlineData("Proceed? [Y/N]:")]
	[InlineData("CONTINUE? [Y/N]:")]
	[InlineData("ARE YOU SURE TO CONTINUE?[Y/N]")]
	public async Task SaveConfigAsync_WithARecognisedQuestion_AnswersY(string question)
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		ReplaceInReplies(transport, DEFAULT_CONFIRMATION, question);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["save\n", "y\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that a question whose line does not end in a yes/no choice is not answered: the save waits for the bound of five minutes and fails.
	/// </summary>
	/// <param name="question">The text of the question that replaces the default.</param>
	[Theory]
	[InlineData("Continue?")]
	[InlineData("Are you sure to continue?")]
	[InlineData("Continue? [Y/N]: later")]
	public async Task SaveConfigAsync_WithAnUnrecognisedQuestion_DoesNotAnswerAndFailsAtTheBound(string question)
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		ReplaceInReplies(transport, DEFAULT_CONFIRMATION, question);
		int writesAfterOpen = transport.Writes.Count;
		TimeSpan before = _time.Elapsed;

		// Act
		Task<string> save = session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		await Assert.ThrowsAnyAsync<NetTillerException>(() => save);
		Assert.DoesNotContain("y\n", transport.Writes.Skip(writesAfterOpen));
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(295), TimeSpan.FromSeconds(310));
	}

	/// <summary>
	/// Verifies the bound of five minutes for a save to finish after the answer: a save that ends at 5, 101 or 300 seconds succeeds, and one that ends at 301 seconds fails.
	/// </summary>
	/// <param name="seconds">The time between the answer and the end of the save.</param>
	/// <param name="succeeds">Whether the save succeeds.</param>
	[Theory]
	[InlineData(5, true)]
	[InlineData(101, true)]
	[InlineData(300, true)]
	[InlineData(301, false)]
	public async Task SaveConfigAsync_WhenTheSaveEndsLate_WaitsFiveMinutes(int seconds, bool succeeds)
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		DelayRepliesTo(transport, "y\n", TimeSpan.FromSeconds(seconds));

		// Act
		Task<string> save = session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		if (succeeds)
		{
			await save;
			Assert.Equal(1, device.SaveCount);
		}
		else
		{
			await Assert.ThrowsAnyAsync<NetTillerException>(() => save);
		}
	}

	#endregion

	/// <summary>Plays a device whose user-view prompt is the given text everywhere the scripted device prints its own.</summary>
	/// <param name="device">The scripted device.</param>
	/// <param name="prompt">The prompt to print.</param>
	/// <returns>The transport.</returns>
	private ScriptedDeviceTransport AttachWithPrompt(HuaweiScript device, string prompt)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		string first = transport.ReadAvailable();
		ReplaceInReplies(transport, USER_PROMPT, prompt);
		transport.Emit(first.Replace(USER_PROMPT, prompt, StringComparison.Ordinal));
		return transport;
	}

	/// <summary>Makes the device print different text in place of a text it would print.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="original">The text to replace.</param>
	/// <param name="replacement">The text to print instead.</param>
	private static void ReplaceInReplies(ScriptedDeviceTransport transport, string original, string replacement)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		transport.Responder = data => scripted(data)?.Select(chunk => chunk with { Text = chunk.Text.Replace(original, replacement, StringComparison.Ordinal) }).ToList();
	}

	/// <summary>Makes the device answer a write after a delay.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="write">The write.</param>
	/// <param name="delay">The time between the write and the answer.</param>
	private static void DelayRepliesTo(ScriptedDeviceTransport transport, string write, TimeSpan delay)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		transport.Responder = data => data == write ? scripted(data)?.Select(chunk => chunk with { Delay = delay }).ToList() : scripted(data);
	}
}
