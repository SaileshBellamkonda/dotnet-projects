// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the preparation of an IOS or NX-OS session and of the prompts and text it reads afterwards.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoPreparationEchoTests
{
	private const string WIDTH_WRITE = "terminal width 511\n";

	private const string LONG_HOST = "very-long-host-name-of-a-core-router-01";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that the session opens, sends the width before the paging command and works, however the device shows the echo of the width command.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", true, "whole")]
	[InlineData("cisco_ios", false, "wrapped")]
	[InlineData("cisco_ios", true, "repainted")]
	[InlineData("cisco_ios", false, "shortened")]
	[InlineData("cisco_ios", true, "scrolled")]
	[InlineData("cisco_ios", true, "split")]
	[InlineData("cisco_ios", true, "old-prompt-first")]
	[InlineData("cisco_nxos", true, "whole")]
	[InlineData("cisco_nxos", false, "wrapped")]
	[InlineData("cisco_nxos", true, "shortened")]
	[InlineData("cisco_nxos", true, "split")]
	public async Task OpenAsync_WhateverTheWidthEchoLooksLike_PreparesTheSession(string deviceType, bool privileged, string echo)
	{
		// Arrange
		CiscoCliStub device = new(_time, LONG_HOST, privileged);
		string prompt = LONG_HOST + (privileged ? "#" : ">");
		device.Transport.On(WIDTH_WRITE, WidthReply(echo, prompt));
		device.Replies["show clock"] = "12:00\r\n";

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, device.Transport, _time);
		CommandResult result = await session.SendCommandAsync("show clock", cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", WIDTH_WRITE, "terminal length 0\n", "\n"], device.Transport.Writes.Take(4));
		Assert.Equal("12:00", result.Output.TrimEnd());
	}

	/// <summary>
	/// Verifies that a device that answers at once is opened with no more quiet waiting than the four windows of the preparation.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_nxos")]
	public async Task OpenAsync_DeviceAnswersAtOnce_WaitsAtMostFourQuietWindows(string deviceType)
	{
		// Arrange
		CiscoCliStub device = new(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, device.Transport, _time);

		// Assert
		Assert.True(_time.Elapsed <= TimeSpan.FromMilliseconds(800), $"Opening waited {_time.Elapsed}.");
	}

	/// <summary>
	/// Verifies which texts end the read of the reply to the width command: a prompt on a line after the command, in any mode, and nothing of the echo.
	/// </summary>
	[Theory]
	[InlineData("terminal width 511\nrouter#", true)]
	[InlineData("terminal width 511\nrouter> ", true)]
	[InlineData("terminal width 511\nrouter(config)#", true)]
	[InlineData("terminal wid$\nrouter#", true)]
	[InlineData("router#", false)]
	[InlineData("router#terminal width 511", false)]
	[InlineData("terminal wid\nth 511", false)]
	[InlineData("terminal width 511\n", false)]
	public void Width_Expect_EndsAtAPromptOnALaterLine(string text, bool ends)
	{
		// Arrange
		string? expect = CiscoPlatform.Width.Expect;

		// Act
		Assert.NotNull(expect);
		bool matched = Regex.IsMatch(text, expect, RegexOptions.None, TimeSpan.FromSeconds(1));

		// Assert
		Assert.False(CiscoPlatform.Width.VerifyEcho);
		Assert.Equal(ends, matched);
	}

	/// <summary>
	/// Verifies that a host name cut in the IOS configuration prompt, and the whole one of NX-OS, are both recognised in every mode.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", 20)]
	[InlineData("cisco_nxos", int.MaxValue)]
	public async Task SendConfigAsync_WithALongHostName_RecognisesEveryPrompt(string deviceType, int configHostLength)
	{
		// Arrange
		CiscoCliStub device = new(_time, LONG_HOST, privileged: false, configHostLength);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, device.Transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname x"], cancellationToken: Ct);

		// Assert
		Assert.False(result.ErrorDetected);
		Assert.Contains("hostname x\n", device.Transport.Writes);
		Assert.Contains("end\n", device.Transport.Writes);
	}

	/// <summary>
	/// Verifies that NX-OS removes escape sequences and reads each of its long line ends as one, wherever the text outside an escape sequence is split between two arrivals.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_NxosLineEndsSplitAnywhere_GivesCleanLines()
	{
		// Arrange
		const string reply = "show x\r\r\n\rone\u001b[K\r\r\n\rtwo\r\r\n\u001b[32mthree\u001b[0m\r\nrouter#";
		int split = 0;
		CiscoCliStub device = new(_time);
		device.Transport.OnRegex("^show x\n$", _ => [new ScriptChunk(reply[..split]), new ScriptChunk(reply[split..], TimeSpan.FromMilliseconds(20))]);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", device.Transport, _time);
		List<(int Split, string Output)> wrong = [];
		HashSet<int> insideEscape = [.. Regex.Matches(reply, @"\u001b\[[0-9;]*[A-Za-z]", RegexOptions.None, TimeSpan.FromSeconds(1))
			.SelectMany(static escape => Enumerable.Range(escape.Index + 1, escape.Length - 1))];

		// Act
		for (split = 1; split < reply.Length; split++)
		{
			if (insideEscape.Contains(split))
			{
				continue;
			}

			CommandResult result = await session.SendCommandAsync("show x", cancellationToken: Ct);
			if (!string.Equals(result.Output.TrimEnd(), "one\ntwo\nthree", StringComparison.Ordinal))
			{
				wrong.Add((split, result.Output));
			}
		}

		// Assert
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies what the NX-OS line-end expression claims.
	/// </summary>
	[Theory]
	[InlineData("a\r\nb", "a|b")]
	[InlineData("a\r\r\nb", "a|b")]
	[InlineData("a\r\r\n\rb", "a|b")]
	[InlineData("a\r\r\n\r\r\r\n\rb", "a||b")]
	public void LinefeedPattern_ReadsEachRunAsOneLineEnd(string text, string expected)
	{
		// Arrange
		Regex lineEnds = new(CiscoNxosPlatform.LINEFEED_PATTERN, RegexOptions.None, TimeSpan.FromSeconds(1));

		// Act
		string actual = lineEnds.Replace(text, "|");

		// Assert
		Assert.Equal(expected, actual);
	}

	private static ScriptChunk[] WidthReply(string echo, string prompt)
	{
		TimeSpan step = TimeSpan.FromMilliseconds(50);
		return echo switch
		{
			"whole" => [new ScriptChunk("terminal width 511\r\n" + prompt)],
			"wrapped" => [new ScriptChunk("terminal wid\r\nth 511\r\n" + prompt)],
			"repainted" => [new ScriptChunk("terminal wid \rth 511\r\n" + prompt)],
			"shortened" => [new ScriptChunk("terminal wid$\r\n" + prompt)],
			"scrolled" => [new ScriptChunk("terminal wid\b\b\b\b$ width 511\r\n" + prompt)],
			"split" => [new ScriptChunk("term"), new ScriptChunk("inal width 511\r", step), new ScriptChunk("\n" + prompt[..4], step * 2), new ScriptChunk(prompt[4..], step * 3)],
			"old-prompt-first" => [new ScriptChunk("\r\n" + prompt), new ScriptChunk("terminal width 511\r\n" + prompt, step * 10)],
			_ => throw new ArgumentOutOfRangeException(nameof(echo), echo, "Unknown echo shape."),
		};
	}
}
