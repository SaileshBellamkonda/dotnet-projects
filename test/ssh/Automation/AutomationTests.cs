// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Automation.Doubles;

namespace GoldBull.Ssh.Automation;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AutomationTests : IAsyncLifetime
{
	private const string CANARY = "canary-secret-4711";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly FakeShell _shell = new();
	private readonly ManualTimeProvider _time = new();
	private readonly RecordingLogger _log = new();

	public AutomationTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	public async ValueTask DisposeAsync()
	{
		await _shell.DisposeAsync();
		_timeout.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-AUTO-001")]
	public async Task ExpectedPrompt_IsAnsweredOnce()
	{
		Task<SshAutomationResult> running = Automation().RunAsync([new SshAutomationStep { ExpectText = "name: ", Send = "alice\n" }], Token);

		await _shell.WriteAsync("name: ");
		SshAutomationResult result = await running;

		Assert.Equal("alice\n", _shell.Sent);
		Assert.Equal("name: ", Assert.Single(result.Matches));
	}

	[Fact]
	[Trait("Case", "TC-AUTO-002")]
	public async Task ControlSequencesInsideAPrompt_AreRemovedBeforeMatching()
	{
		SshAutomation automation = Automation(new SshAutomationOptions { Encoding = SshTerminalEncoding.EightBit });
		Task<SshAutomationResult> running = automation.RunAsync([new SshAutomationStep { ExpectText = "Password:" }], Token);

		await _shell.WriteAsync((byte[])[.. "Pass\u001b[1;31mword:"u8, 0x9B, .. "0m"u8]);

		Assert.Equal("Password:", Assert.Single((await running).Matches));
	}

	[Fact]
	[Trait("Case", "TC-AUTO-003")]
	public async Task SequenceSplitAcrossReads_IsMatchedOnce()
	{
		Task<SshAutomationResult> running = Automation().RunAsync([new SshAutomationStep { ExpectText = "ok>", Send = "next\n" }], Token);

		foreach (byte value in "ok\u001b[32m>"u8.ToArray())
		{
			await _shell.WriteAsync(new[] { value });
			await Task.Delay(5, Token);
		}

		Assert.Equal("ok>", Assert.Single((await running).Matches));
		Assert.Equal("next\n", _shell.Sent);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-004")]
	public void ParameterIntermediateAndFinalBytes_AreRead()
	{
		SshTerminalParser parser = new();

		IReadOnlyList<SshTerminalToken> tokens = parser.Parse("\u001b[?25l\u001b[;5H\u001b[4 q"u8);

		Assert.All(tokens, static token => Assert.Equal(SshTerminalTokenKind.ControlSequence, token.Kind));
		Assert.Equal(3, tokens.Count);
		Assert.Equal('?', tokens[0].PrivateMarker);
		Assert.Equal([25], tokens[0].Parameters);
		Assert.Equal('l', tokens[0].Final);
		Assert.Equal([null, 5], tokens[1].Parameters);
		Assert.Equal('H', tokens[1].Final);
		Assert.Equal([4], tokens[2].Parameters);
		Assert.Equal(" ", tokens[2].Intermediates);
		Assert.Equal('q', tokens[2].Final);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-005")]
	public void C1Controls_AreReadInBothForms()
	{
		byte[] eightBit = [0x9B, .. "31mx"u8];

		Assert.Equal("x", Text(new SshTerminalParser(SshTerminalEncoding.EightBit).Parse(eightBit)));
		Assert.Equal("x", Text(new SshTerminalParser().Parse("\u001b[31mx"u8)));
	}

	[Theory]
	[InlineData('_')]
	[InlineData('P')]
	[InlineData(']')]
	[InlineData('^')]
	[InlineData('X')]
	[Trait("Case", "TC-AUTO-006")]
	public void ControlStrings_AreRemovedWhole(char opener)
	{
		IReadOnlyList<SshTerminalToken> tokens = new SshTerminalParser().Parse(Encoding.ASCII.GetBytes($"\u001b{opener}content\u001b\\x"));

		Assert.Equal("x", Text(tokens));
		Assert.Single(tokens, static token => token.Kind == SshTerminalTokenKind.ControlString);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-007")]
	public void Bel_EndsAnOperatingSystemCommand()
	{
		Assert.Equal("prompt> ", Text(new SshTerminalParser().Parse("\u001b]0;title\aprompt> "u8)));
	}

	[Fact]
	[Trait("Case", "TC-AUTO-008")]
	public void Utf8C1Character_IsAControlAndOtherCharactersStay()
	{
		IReadOnlyList<SshTerminalToken> tokens = new SshTerminalParser().Parse(Encoding.UTF8.GetBytes("a\u009b2Jb\u00dbc"));

		Assert.Equal("ab\u00dbc", Text(tokens));
		Assert.Equal('J', Assert.Single(tokens, static token => token.Kind == SshTerminalTokenKind.ControlSequence).Final);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-009")]
	public void CsiByteInsideAUtf8Character_StartsNoSequence()
	{
		SshTerminalParser parser = new();

		List<SshTerminalToken> tokens = [.. parser.Parse([(byte)'a', 0xC3]), .. parser.Parse([0x9B, (byte)'1', (byte)'m'])];

		Assert.Equal("a\u00db1m", Text(tokens));
		Assert.All(tokens, static token => Assert.Equal(SshTerminalTokenKind.Text, token.Kind));
	}

	[Theory]
	[InlineData('[', '0', 4097, 4096)]
	[InlineData(']', 'a', 65537, 65536)]
	[Trait("Case", "TC-AUTO-010")]
	public void UnendedSequencesAndStrings_AreBoundedAndLeftBehind(char opener, char filler, int length, int bound)
	{
		SshTerminalParser parser = new();

		parser.Parse(Encoding.ASCII.GetBytes("\u001b" + opener + new string(filler, length)));

		Assert.InRange(parser.HeldBytes, 0, bound);
		Assert.Contains("ready>", Text(parser.Parse("ready>"u8)), StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-011")]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seed gives the same bytes at every run.")]
	public void MalformedInput_DoesNotThrowOrSwallowWhatFollows()
	{
		byte[] noise = new byte[4096];
		new Random(4711).NextBytes(noise);
		byte[][] inputs = [[0x1B], [0x1B, (byte)'[', 0x01], [0x80], noise];

		foreach (byte[] input in inputs)
		{
			SshTerminalParser parser = new();
			parser.Parse(input);

			Assert.Contains("after", Text(parser.Parse("\u001b\\\r\nafter"u8)), StringComparison.Ordinal);
		}
	}

	[Fact]
	[Trait("Case", "TC-AUTO-012")]
	public async Task MissingPrompt_TimesOutAfterThirtySecondsAndSendsNothing()
	{
		Task<SshAutomationResult> running = Automation().RunAsync([new SshAutomationStep { ExpectText = "never> ", Send = "late\n" }], Token);
		await Task.Delay(100, Token);

		_time.Advance(TimeSpan.FromSeconds(30) - TimeSpan.FromMilliseconds(1));
		await Task.Delay(100, Token);
		Assert.False(running.IsCompleted);
		_time.Advance(TimeSpan.FromMilliseconds(1));

		SshAutomationException failure = await Assert.ThrowsAsync<SshAutomationException>(() => running);
		Assert.Equal(SshAutomationFailure.Timeout, failure.Failure);
		Assert.Equal(string.Empty, _shell.Sent);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-013")]
	public async Task OutputThatNeverMatches_FailsAtTheBufferLimit()
	{
		Task<SshAutomationResult> running = Automation().RunAsync([new SshAutomationStep { ExpectText = "never> " }], Token);
		int written = 0;

		while (!running.IsCompleted)
		{
			await _shell.WriteAsync(new string('x', 4096));
			written += 4096;
			await Task.Delay(1, Token);
		}

		SshAutomationException failure = await Assert.ThrowsAsync<SshAutomationException>(() => running);
		Assert.Equal(SshAutomationFailure.BufferLimit, failure.Failure);
		Assert.True(written >= 64 * 1024);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-014")]
	public async Task HeavilyBacktrackingPattern_FailsAtTheMatchTimeLimit()
	{
		Task<SshAutomationResult> running = Automation().RunAsync([new SshAutomationStep { ExpectPattern = "(a+)+$" }], Token);

		await _shell.WriteAsync(new string('a', 40) + "!");

		SshAutomationException failure = await Assert.ThrowsAsync<SshAutomationException>(() => running);
		Assert.Equal(SshAutomationFailure.MatchTimeout, failure.Failure);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-AUTO-015")]
	public async Task SecretAnswer_IsInNoLogRecordingTranscriptOrError(bool succeeds)
	{
		// The channel is one of a client library that has a recorder, so that whatever the client records is seen here.
		await using PromptingClient client = await PromptingClient.ConnectAsync(CANARY.Length + 1, succeeds ? "\r\n$ " : string.Empty, _log, Token);
		Task<SshAutomationResult> running = new SshAutomation(client.Channel, options: null, _time, _log).RunAsync(
			[new SshAutomationStep { ExpectText = "Password:", Send = CANARY + "\n", Secret = true }, new SshAutomationStep { ExpectText = "$ " }],
			Token);
		Assert.Equal(CANARY + "\n", await client.Answer.WaitAsync(Token));
		string seen;

		if (succeeds)
		{
			seen = (await running).Transcript;
		}
		else
		{
			await Task.Delay(100, Token);
			_time.Advance(TimeSpan.FromSeconds(30));
			SshAutomationException failure = await Assert.ThrowsAsync<SshAutomationException>(() => running);
			seen = failure.Transcript;
			Assert.DoesNotContain(CANARY, failure.ToString(), StringComparison.Ordinal);
		}

		Assert.Contains("Password:", seen, StringComparison.Ordinal);
		Assert.DoesNotContain(CANARY, seen, StringComparison.Ordinal);
		Assert.NotEqual(string.Empty, _log.Text);
		Assert.DoesNotContain(CANARY, _log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(CANARY, client.Recorder.Text, StringComparison.Ordinal);
	}

	// The server may echo what it was sent, whole or with control sequences between the characters.
	[Theory]
	[InlineData("canary-secret-4711")]
	[InlineData("canary\u001b[0m-secret\u001b[1m-4711")]
	[InlineData("\u001b]0;canary-secret-4711\a")]
	[Trait("Case", "TC-AUTO-015")]
	public async Task SecretThatTheOutputRepeats_IsInNoTranscriptOrMatch(string echo)
	{
		Task<SshAutomationResult> running = Automation().RunAsync(
			[new SshAutomationStep { ExpectText = "Password:", Send = CANARY + "\n", Secret = true }, new SshAutomationStep { ExpectPattern = "(?s)^.*\\$ " }],
			Token);
		await _shell.WriteAsync("Password:");
		await _shell.UntilSentAsync(CANARY, Token);

		await _shell.WriteAsync(echo + "\r\n$ ");
		SshAutomationResult result = await running;

		Assert.DoesNotContain(CANARY, result.Transcript, StringComparison.Ordinal);
		Assert.All(result.Matches, static match => Assert.DoesNotContain(CANARY, match, StringComparison.Ordinal));
		Assert.DoesNotContain(CANARY, _log.Text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("(a+)+$", null)]
	[InlineData(null, "never> ")]
	[Trait("Case", "TC-AUTO-014")]
	public async Task Failure_CarriesNoOutputInItsMessageOrCause(string? pattern, string? text)
	{
		Task<SshAutomationResult> running = Automation(new SshAutomationOptions { BufferLimit = 32 })
			.RunAsync([new SshAutomationStep { ExpectPattern = pattern, ExpectText = text }], Token);

		await _shell.WriteAsync(new string('a', 40) + "!");

		SshAutomationException failure = await Assert.ThrowsAsync<SshAutomationException>(() => running);
		Assert.DoesNotContain("aaaa", failure.ToString(), StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-012")]
	public void LimitsThatWouldNotBound_AreRefused()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => Automation(new SshAutomationOptions { Timeout = System.Threading.Timeout.InfiniteTimeSpan }));
		Assert.Throws<ArgumentOutOfRangeException>(() => Automation(new SshAutomationOptions { MatchTimeout = TimeSpan.Zero }));
		Assert.Throws<ArgumentOutOfRangeException>(() => Automation(new SshAutomationOptions { BufferLimit = 0 }));
	}

	[Fact]
	[Trait("Case", "TC-AUTO-016")]
	public async Task RepeatedPrompt_FailsTheScriptAfterTheSecretWasSentOnce()
	{
		Task<SshAutomationResult> running = Automation().RunAsync(
			[new SshAutomationStep { ExpectText = "Password:", Send = CANARY + "\n", Secret = true }, new SshAutomationStep { ExpectText = "$ " }],
			Token);
		await _shell.WriteAsync("Password:");
		await _shell.UntilSentAsync(CANARY, Token);

		await _shell.WriteAsync("\r\nSorry, try again.\r\nPassword:");

		SshAutomationException failure = await Assert.ThrowsAsync<SshAutomationException>(() => running);
		Assert.Equal(SshAutomationFailure.RepeatedPrompt, failure.Failure);
		Assert.Equal(CANARY + "\n", _shell.Sent);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-017")]
	public async Task PromptShownBeforeItsCommand_IsNotAnswered()
	{
		await _shell.WriteAsync("Welcome. Password:\r\n");
		Task<SshAutomationResult> running = Automation().RunAsync(
			[new SshAutomationStep { Send = "sudo id\n" }, new SshAutomationStep { ExpectText = "Password:", Send = CANARY + "\n", Secret = true }],
			Token);
		await _shell.UntilSentAsync("sudo id\n", Token);

		await Task.Delay(200, Token);
		Assert.Equal("sudo id\n", _shell.Sent);
		await _shell.WriteAsync("Password:");

		await running;
		Assert.Equal("sudo id\n" + CANARY + "\n", _shell.Sent);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-018")]
	public async Task PromptOverwrittenByCursorMoves_StillMatches()
	{
		Task<SshAutomationResult> running = Automation().RunAsync([new SshAutomationStep { ExpectText = "Password:" }], Token);

		await _shell.WriteAsync("Password:\r\u001b[2K\u001b[1Aall clear");

		Assert.Equal("Password:", Assert.Single((await running).Matches));
	}

	[Fact]
	[Trait("Case", "TC-AUTO-019")]
	public async Task ControlCharacters_AreEscapedInTheTranscript()
	{
		Task<SshAutomationResult> running = Automation().RunAsync([new SshAutomationStep { ExpectText = "done> " }], Token);

		await _shell.WriteAsync("a\u001b]0;x\ab\u001b[2Jdone> ");
		string transcript = (await running).Transcript;

		Assert.Contains(@"\x1b]0;x\x07", transcript, StringComparison.Ordinal);
		Assert.Contains(@"\x1b[2J", transcript, StringComparison.Ordinal);
		Assert.DoesNotContain("\u001b", transcript, StringComparison.Ordinal);
		Assert.DoesNotContain("\a", transcript, StringComparison.Ordinal);
		Assert.DoesNotContain("\u001b", _log.Text, StringComparison.Ordinal);
		Assert.Equal(@"\x1b[2J\x07\x9b", SshTerminalText.Escape("\u001b[2J\a\u009b"));
	}

	[Fact]
	[Trait("Case", "TC-AUTO-020")]
	public async Task ClosedChannel_FailsTheWaitAtOnce()
	{
		Task<SshAutomationResult> running = Automation().RunAsync([new SshAutomationStep { ExpectText = "never> " }], Token);
		await Task.Delay(100, Token);

		await _shell.CloseAsync();

		SshAutomationException failure = await Assert.ThrowsAsync<SshAutomationException>(() => running.WaitAsync(Token));
		Assert.Equal(SshAutomationFailure.ChannelClosed, failure.Failure);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-021")]
	public async Task CancelledScript_EndsAndSendsNothingMore()
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<SshAutomationResult> running = Automation().RunAsync([new SshAutomationStep { ExpectText = "go> ", Send = "gone\n" }], stop.Token);
		await Task.Delay(100, Token);

		await stop.CancelAsync();
		await Task.WhenAny(running).WaitAsync(Token);
		await _shell.WriteAsync("go> ");
		await Task.Delay(100, Token);

		Assert.True(running.IsCanceled);
		Assert.Equal(string.Empty, _shell.Sent);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-022")]
	public async Task StandardError_IsMatchedOnlyWhenTheStepNamesIt()
	{
		SshAutomation automation = Automation();
		Task<SshAutomationResult> output = automation.RunAsync([new SshAutomationStep { ExpectText = "Password:", Send = "no\n" }], Token);
		await _shell.WriteErrorAsync("Password:");
		await Task.Delay(100, Token);
		_time.Advance(TimeSpan.FromSeconds(30));
		SshAutomationException failure = await Assert.ThrowsAsync<SshAutomationException>(() => output);

		await automation.RunAsync([new SshAutomationStep { ExpectText = "Password:", Source = SshAutomationSource.StandardError, Send = "yes\n" }], Token);

		Assert.Equal(SshAutomationFailure.Timeout, failure.Failure);
		Assert.Equal("yes\n", _shell.Sent);
	}

	[Fact]
	[Trait("Case", "TC-AUTO-023")]
	public async Task SecondScriptWhileOneRuns_IsRefused()
	{
		SshAutomation automation = Automation();
		Task<SshAutomationResult> first = automation.RunAsync([new SshAutomationStep { ExpectText = "go> ", Send = "first\n" }], Token);

		await Assert.ThrowsAsync<InvalidOperationException>(() => automation.RunAsync([new SshAutomationStep { Send = "second\n" }], Token));
		await _shell.WriteAsync("go> ");
		await first;

		Assert.Equal("first\n", _shell.Sent);
	}

	private static string Text(IEnumerable<SshTerminalToken> tokens) =>
		string.Concat(tokens.Where(static token => token.Kind == SshTerminalTokenKind.Text).Select(static token => token.Text));

	private SshAutomation Automation(SshAutomationOptions? options = null) => new(_shell, options, _time, _log);
}
