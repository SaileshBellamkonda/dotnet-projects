// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class CommandOutputRedactionTests
{
	#region Terminal control characters

	/// <summary>
	/// Verifies that a value that the device split from its keyword with a carriage return that ends no line is masked, and that the next operation does not remember it.
	/// </summary>
	[Fact]
	public async Task ALineThatALoneReturnSplitOff_IsMaskedForThatOperation()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time, static script =>
		{
			script.ShowOutputs["show pw"] = ["password: \rLONEVALUE", "hostname r1"];
			script.ShowOutputs["show again"] = ["LONEVALUE"];
		});
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		CommandResult split = await session.SendCommandAsync("show pw", cancellationToken: Ct);
		CommandResult again = await session.SendCommandAsync("show again", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("LONEVALUE", split.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", split.Output, StringComparison.Ordinal);
		Assert.Equal("LONEVALUE", Normalized(again.Output));
	}

	/// <summary>
	/// Verifies that a line that the device rewrites with a carriage return, a backspace or a terminal sequence hands out none of the value it hides, while the other lines of the output are kept.
	/// </summary>
	/// <param name="line">The line as the device writes it.</param>
	[Theory]
	[InlineData("zzzz-server community HIDDENVALUE RO\rsnmp")]
	[InlineData("snmp-server comm\u001b7x\u001b8unity HIDDENVALUE RO")]
	[InlineData("snmp-server commux\bnity HIDDENVALUE RO")]
	[InlineData("password \u001b[5G HIDDENVALUE")]
	public async Task ARewrittenLine_HandsOutNothingOfTheValueItHides(string line)
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time, script => script.ShowOutputs["show rewritten"] = [line, "hostname r1"]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show rewritten", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("HIDDENVALUE", result.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that on a platform whose escape sequences are taken out of what it prints, a line that a sequence rewrites, splits or shortens is judged as the device wrote it.
	/// </summary>
	/// <param name="line">The line as the device writes it.</param>
	/// <param name="value">The value that must not be handed out.</param>
	[Theory]
	[InlineData("Xite-token HIDDENVALUE\u001b[1Gs", "HIDDENVALUE")]
	[InlineData("snmp-server community\u001bEHIDDENVALUE", "HIDDENVALUE")]
	[InlineData("snmp-server community\u001b[1LHIDDENVALUE", "HIDDENVALUE")]
	[InlineData("zz s3cret TOKENVALUE\u001b[1G", "TOKENVALUE")]
	public async Task ARewrittenLineOfAPlatformThatStripsSequences_HandsOutNothingOfTheValue(string line, string value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		shell.Outputs["show-rewritten"] = [line, "hostname r1"];
		ScriptedDeviceTransport transport = shell.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, time);
		session.RedactOutputWith(new ConfigRedaction(expressions: [new Regex(@"^site-token (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]));

		// Act
		CommandResult result = await session.SendCommandAsync("show-rewritten", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain(value, result.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a carriage return with nothing shown before it on its line, as a shell writes one after it turns bracketed paste off, masks nothing of the line that follows it.
	/// </summary>
	/// <param name="line">The line as the device writes it.</param>
	[Theory]
	[InlineData("\u001b[?2004l\rlab-host")]
	[InlineData("\u001b[1m\u001b[0m\rlab-host")]
	[InlineData("  \t\rlab-host")]
	[InlineData("\u001b[?2004l \r\u001b[0m\rlab-host")]
	public async Task AReturnWithNothingShownBeforeIt_MasksNothing(string line)
	{
		// Arrange
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		shell.Outputs["hostname"] = [line];
		ScriptedDeviceTransport transport = shell.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, time);
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("hostname", cancellationToken: Ct);

		// Assert
		Assert.Contains("lab-host", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("<redacted>", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a carriage return after shown text still masks what follows it, that a sequence that can rewrite the line still masks it, and that a secret that follows a return with nothing before it is masked by the rules.
	/// </summary>
	/// <param name="line">The line as the device writes it.</param>
	[Theory]
	[InlineData("visible\rHIDDENVALUE")]
	[InlineData("\u001b[?2004lx\rHIDDENVALUE")]
	[InlineData("\u001b[K\rHIDDENVALUE")]
	[InlineData("\u001b[?2004l\renable secret 5 HIDDENVALUE")]
	public async Task AReturnThatCanHideSomething_StillMasks(string line)
	{
		// Arrange
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		shell.Outputs["hostname"] = [line, "hostname r1"];
		ScriptedDeviceTransport transport = shell.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, time);
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("hostname", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("HIDDENVALUE", result.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a line that showed text before what the tracker was told to forget still splits at a return that comes later, and that the next line starts with nothing shown.
	/// </summary>
	[Fact]
	public void RawLineTracker_ALineThatShowedText_StaysShownAcrossForgettingUntilItEnds()
	{
		// Arrange
		RawLineTracker tracker = new();
		tracker.Scan("lab-host:~$ ");
		tracker.Forget();

		// Act
		tracker.Scan("\rafter\r\n\u001b[?2004l\rfresh\r\n");

		// Assert
		Assert.True(Hidden(tracker, "after"));
		Assert.False(Hidden(tracker, "fresh"));
	}

	/// <summary>
	/// Verifies that a line that was too long to keep counts as one that showed text: what the tracker cut can have held a keyword.
	/// </summary>
	[Fact]
	public void RawLineTracker_AReturnAfterALineThatWasCut_IsNotTakenForOneWithNothingShownBeforeIt()
	{
		// Arrange
		RawLineTracker tracker = new();
		RawLineTracker forgotten = new();

		// Act
		tracker.Scan(new string(' ', 70000) + "password \rVALUE\r\n");
		forgotten.Scan(new string(' ', 70000) + "password ");
		forgotten.Forget();
		forgotten.Scan("\rVALUE\r\n");

		// Assert
		Assert.True(tracker.Overflowed);
		Assert.True(Hidden(forgotten, "VALUE"));
	}

	/// <summary>
	/// Verifies that when a device rewrites more than the session can keep track of, every line of the output is masked.
	/// </summary>
	[Fact]
	public async Task MoreRewritingThanTheSessionKeeps_MasksEveryLine()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time, static script => script.ShowOutputs["show long"] = [new string('v', 70000) + "\b", "hostname r1"]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show long", cancellationToken: Ct);

		// Assert
		AssertAllMasked(result.Output);
	}

	/// <summary>
	/// Verifies that what was learned about a line stays while the line is still buffered: text that arrived behind a prompt is handed out by the next operation, and is masked there too.
	/// </summary>
	[Fact]
	public async Task ARewrittenLineThatTheNextOperationHandsOut_IsStillMasked()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);
		string prompt = session.BasePrompt + "#";
		_ = transport.OnRegex("^show retain", _ => [new ScriptChunk("show retain\r\nhostname r1\r\n" + prompt + "\r\nLOG: \rRETAINEDVALUE\r\n")]);

		// Act
		CommandResult first = await session.SendCommandAsync("show retain", new CommandOptions { ReplyEndPattern = Regex.Escape(prompt) }, Ct);
		CommandResult next = await session.SendCommandAsync("show host", new CommandOptions { RefreshPrompt = false, VerifyCommandEcho = false }, Ct);

		// Assert
		Assert.Contains("hostname r1", first.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r3", next.Output, StringComparison.Ordinal);
		Assert.Contains("<redacted>", next.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("RETAINEDVALUE", first.Output + next.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a line that its raw text and what the engine makes of it can read differently hands out nothing of the value it hides, while the other lines of the output are kept: a value behind a sequence that is never ended,
	/// behind the tabs of a line that a carriage return writes over, or around a sequence that stands in another or that a backspace completes.
	/// </summary>
	/// <param name="deviceType">A platform that keeps escape sequences, or one that takes them out.</param>
	/// <param name="line">The line as the device writes it, with the value written as HIDDEN and VALUE.</param>
	[Theory]
	[InlineData("cisco_ios", "snmp-server community \u001b]\rHIDDENVALUE")]
	[InlineData("linux", "snmp-server community \u001b]\rHIDDENVALUE")]
	[InlineData("cisco_ios", "snmp-server community \u001b]0;\rHIDDENVALUE\r\u0007")]
	[InlineData("linux", "snmp-server community \u001b]0;\rHIDDENVALUE\r\u0007")]
	[InlineData("cisco_ios", "password \rHIDDEN\u001b[\u001b[0mmVALUE")]
	[InlineData("linux", "password \rHIDDEN\u001b[\u001b[0mmVALUE")]
	[InlineData("cisco_ios", "\t\t HIDDENVALUE\renable password")]
	[InlineData("linux", "\t\t HIDDENVALUE\renable password")]
	[InlineData("cisco_ios", "password \rHIDDEN\u001b[\bmVALUE")]
	[InlineData("linux", "password \rHIDDEN\u001b[\bmVALUE")]
	[InlineData("linux", "x\u001b] \u001bEHIDDEN\u001b[\u001b[0mmVALUE")]
	[InlineData("cisco_ios", "password \u001b]0;HIDDENVALUE")]
	[InlineData("linux", "password \u001b]0;HIDDENVALUE")]
	public async Task ALineThatCanBeReadTwoWays_HandsOutNothingOfTheValue(string deviceType, string line)
	{
		// Arrange
		ManualTimeProvider time = new();
		string[] lines = [line, "hostname r1"];
		LinuxShellScript shell = new();
		shell.Outputs["show-two-ways"] = lines;
		ScriptedDeviceTransport transport = string.Equals(deviceType, "linux", StringComparison.Ordinal) ? shell.Attach(time) : Cisco(time, script => script.ShowOutputs["show-two-ways"] = lines);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, time);
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show-two-ways", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("HIDDEN", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("VALUE", result.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a line stays masked where the engine splits it and joins it again for a reader: the line end that a sequence brings with it is the Enter key of the session, which can be a carriage return.
	/// </summary>
	[Fact]
	public async Task ALineThatASequenceSplitsWithACarriageReturn_IsStillMasked()
	{
		// Arrange
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		shell.Outputs["show-joined"] = ["zz HID\u001bEDENVALUE", "hostname r1"];
		ScriptedDeviceTransport transport = shell.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("linux", time, enterSequence: "\r"));
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show-joined", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("DENVALUE", result.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a line stays masked where the engine makes no line end of a carriage return that ends none, so that the pieces of the line are handed out as one.
	/// </summary>
	[Fact]
	public async Task ARewrittenLineThatIsHandedOutAsOneLine_IsStillMasked()
	{
		// Arrange
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		shell.Outputs["show-whole"] = ["zz\rHID\u001b[1GDENVALUE", "hostname r1"];
		ScriptedDeviceTransport transport = shell.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("linux", time, normalizeLineEndings: false));
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show-whole", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("DENVALUE", result.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that wherever a device puts control sequences, strings with or without their ends, carriage returns, backspaces or tabs into a line that holds a secret, no run of four characters of the secret is handed out in what the
	/// engine delivers, no control character that can rewrite a line is handed out, and the lines without a secret are kept.
	/// </summary>
	/// <param name="deviceType">A platform that keeps escape sequences, or one that takes them out.</param>
	/// <param name="seed">The seed of the positions, the parameters and the secrets.</param>
	[Theory]
	[InlineData("cisco_ios", 20261126)]
	[InlineData("linux", 20261126)]
	[InlineData("cisco_ios", 7)]
	[InlineData("linux", 7)]
	public async Task ARandomlyRewrittenSecretLine_IsNeverHandedOut(string deviceType, int seed)
	{
		// Arrange
		(string[] lines, string[] secrets, string[] markers) = RewrittenSecretLines(seed);
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		shell.Outputs["show-random"] = lines;
		ScriptedDeviceTransport transport = string.Equals(deviceType, "linux", StringComparison.Ordinal) ? shell.Attach(time) : Cisco(time, script => script.ShowOutputs["show-random"] = lines);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, time);
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show-random", cancellationToken: Ct);

		// Assert
		string[] delivered = result.Output.Split('\n');
		Assert.DoesNotContain(delivered, static line => TerminalForms.HoldsUnsafe(line));
		string shown = string.Concat(delivered.Select(ReadByAPerson));
		string[] handedOut = [.. secrets.SelectMany(secret => Enumerable.Range(0, secret.Length - 3).Select(start => secret.Substring(start, 4)).Where(run => shown.Contains(run, StringComparison.Ordinal)).Select(run => $"seed {seed}: {run} of secret {Array.IndexOf(secrets, secret)}"))];
		Assert.Empty(handedOut);
		Assert.DoesNotContain(markers, marker => !result.Output.Contains(marker, StringComparison.Ordinal));
	}

	// What a person can make of a line: its control sequences taken out until none is left (one can stand in another), then its control characters and white space.
	private static string ReadByAPerson(string line)
	{
		string left = line;
		for (string next = WithoutControlSequences(left); next.Length < left.Length; next = WithoutControlSequences(left))
		{
			left = next;
		}

		return string.Concat(left.Where(static character => !char.IsControl(character) && !char.IsWhiteSpace(character)));
	}

	private static string WithoutControlSequences(string text) => Regex.Replace(text, @"\x1B\[[0-?]*[ -/]*[@-~]", string.Empty, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	// First one line per kind of rewriting and place: every final character of a control sequence, the saves, restores and reverse line feed of the cursor, a carriage return and a backspace, put into the keyword, in front of the
	// value, inside the value and at the end of a line that holds a secret. Then lines with up to three of these, of strings of the operating system command and device control kinds with and without their ends, and of sequences
	// that are broken or stand in one another, at random places; some have the value in front of its keyword, where a return writes the keyword over it, and some begin with tabs and spaces. A line without a secret follows each.
	// The secrets are made of capitals that nothing else of the output uses.
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded generator makes the generated lines repeatable; nothing here is secret.")]
	private static (string[] Lines, string[] Secrets, string[] Markers) RewrittenSecretLines(int seed)
	{
		Random random = new(seed);
		string[] parameters = ["", "1", "5", "2;3", "?25", "?7", "?2004"];
		List<string> inserted = [.. Enumerable.Range(0x40, 0x7F - 0x40).Select(final => "\u001b[" + parameters[random.Next(parameters.Length)] + (char)final), "\u001b7", "\u001b8", "\u001bM", "\r", "\b"];
		(string Before, string After)[] templates = [("snmp-server community ", " RO"), ("enable secret 5 ", ""), ("username bob password ", "")];
		List<string> lines = [];
		List<string> secrets = [];
		List<string> markers = [];
		foreach (string insert in inserted)
		{
			for (int place = 0; place < 4; place++)
			{
				(string before, string after) = templates[random.Next(templates.Length)];
				string secret = NextSecret();
				string line = before + secret + after;
				int position = place switch
				{
					0 => random.Next(1, before.Length - 1),
					1 => before.Length,
					2 => before.Length + random.Next(1, secret.Length),
					_ => line.Length,
				};

				Add(line.Insert(position, insert), secret);
			}
		}

		string[] introducers = ["\u001b]", "\u001b]0;", "\u001b]0;title", "\u001bP", "\u001bP1;2|"];
		string[] terminators = ["", "\u0007", "\u001b\\"];
		string[] broken = ["\u001b", "\u001b[", "\u001b[\u001b[0mm", "\u001b[\u001b[0m1m", "\u001b[\bm", "\u001b\b[0m", "\u001bE", "\u001b[1L", "\u001b] \u001bE", "\u0007"];
		string[] pool =
		[
			.. inserted,
			.. introducers.SelectMany(introducer => terminators.SelectMany(terminator => (string[])[introducer + terminator, introducer + terminator + "\r", introducer + "\r" + terminator])),
			.. broken,
			.. broken.Select(static text => "\r" + text),
		];
		(string Before, string After)[] overwritten = [("\t\t ", "\renable password"), ("\t", "\rusername bob password"), ("  ", " \rsnmp-server community")];
		string[] paddings = ["\t", "\t\t ", "    "];
		for (int index = 0; index < 600; index++)
		{
			(string Before, string After)[] kind = random.Next(4) == 0 ? overwritten : templates;
			(string before, string after) = kind[random.Next(kind.Length)];
			string secret = NextSecret();
			string line = before + secret + after;
			for (int count = random.Next(1, 4); count > 0; count--)
			{
				line = line.Insert(random.Next(line.Length + 1), pool[random.Next(pool.Length)]);
			}

			// A bare introducer in front of a letter can make a colour sequence of it, which takes that letter out of the keyword for a reader too: what is left to the rules then is no line with a secret.
			string coloured = Regex.Replace(line, @"\x1B\[[0-9;:]*m", string.Empty, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
			if (!coloured.Any(static character => char.IsControl(character) && character != '\t') && !coloured.Contains(before, StringComparison.Ordinal))
			{
				continue;
			}

			Add(random.Next(4) == 0 ? paddings[random.Next(paddings.Length)] + line : line, secret);
		}

		return ([.. lines], [.. secrets], [.. markers]);

		string NextSecret() => string.Concat(Enumerable.Range(0, 12).Select(_ => "QZXVWKJYGF"[random.Next(10)]));

		void Add(string line, string secret)
		{
			string marker = $"marker-{markers.Count}-end";
			lines.Add(line);
			lines.Add(marker);
			secrets.Add(secret);
			markers.Add(marker);
		}
	}

	#endregion
}
