// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// The open of a session whose login lands in a shell or at the CLI, and the helper that enters the CLI.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JunosLoginShellTests
{
	private static readonly string[] _settings = ["set cli screen-length 0", "set cli complete-on-space off", "set cli screen-width 511"];

	[Theory]
	[InlineData("root@router% ")]
	[InlineData("% ")]
	[InlineData("  %  ")]
	[InlineData("root@router:~ # ")]
	[InlineData("root@router:RE:0% ")]
	[InlineData("root@router$ ")]
	public async Task Open_InALoginShell_SendsCliOnceBeforeTheFirstSetting(string shell)
	{
		// Arrange
		JunosLoginDevice device = new(shell);

		// Act
		await using DeviceSession session = await device.OpenAsync();

		// Assert
		string[] commands = [.. device.Lines.Where(static line => line.Length > 0)];
		Assert.Equal(["cli", .. _settings], commands);
		Assert.Equal("output", session.StripPrompt("output\nadmin@router> "));
	}

	[Fact]
	public async Task Open_AtTheCli_SendsNoShellCommand()
	{
		// Arrange
		JunosLoginDevice device = new();

		// Act
		await using DeviceSession session = await device.OpenAsync();

		// Assert
		Assert.Equal(_settings, device.Lines.Where(static line => line.Length > 0));
	}

	[Theory]
	[InlineData("admin@router% ")]
	[InlineData("admin@router$ ")]
	[InlineData("admin@router# ")]
	[InlineData("$ ")]
	[InlineData("sh-5.1$ ")]
	public async Task Open_InAnotherShell_TimesOutWithNothingButEnterWritten(string shell)
	{
		// Arrange
		JunosLoginDevice device = new(shell);

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => device.OpenAsync());

		// Assert
		Assert.All(device.Lines, static line => Assert.Empty(line));
	}

	[Theory]
	[InlineData("Junos OS Evolved build #")]
	[InlineData("disk use 90%")]
	[InlineData("contact noc@example.com #")]
	public async Task Open_BannerPieceThatEndsLikeAPrompt_DoesNotDecideTheShellQuestion(string piece)
	{
		// Arrange: the banner stalls behind a character that ends a prompt, and the root shell is ready later.
		JunosLoginDevice device = new("root@router% ", readyAt: TimeSpan.FromSeconds(2));
		_ = device.Transport.Emit(piece).EmitAfter(TimeSpan.FromSeconds(1), " more\r\n");

		// Act
		await using DeviceSession session = await device.OpenAsync();

		// Assert
		Assert.Equal(1, device.Lines.Count(static line => line == "cli"));
		Assert.Equal("output", session.StripPrompt("output\nadmin@router> "));
	}

	/// <summary>
	/// Verifies that the reads of the preparation behind the extra Enter observe the output limit: the open fails on the flooded reply, and nothing is written after the line that caused it. The first prompt and the extra Enter
	/// are covered by <see cref="JunosSessionTests"/>.
	/// </summary>
	/// <param name="line">The written line whose reply is flooded; the empty string is an Enter.</param>
	/// <param name="occurrence">Which writing of that line is flooded.</param>
	[Theory]
	[InlineData("cli", 1)]
	[InlineData("set cli screen-length 0", 1)]
	[InlineData("", 3)]
	public async Task Open_PreparationReplyBeyondTheOutputLimit_FailsForTheLimit(string line, int occurrence)
	{
		// Arrange
		JunosLoginDevice device = new("root@router% ");
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = device.Transport.Responder!;
		int seen = 0;
		device.Transport.Responder = data =>
		{
			IReadOnlyList<ScriptChunk> chunks = scripted(data)!;
			return data.TrimEnd('\r', '\n') == line && ++seen == occurrence
				? [new ScriptChunk(new string('x', 2000) + "\r\n" + chunks[0].Text, chunks[0].Delay)]
				: chunks;
		};

		// Act
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => device.OpenWithOutputLimitAsync(1000));

		// Assert
		Assert.Equal(1000, failure.Limit);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		Assert.Equal(line, device.Lines.Last());
		Assert.Equal(occurrence, device.Lines.Count(written => written == line));
	}

	[Fact]
	public async Task Open_ShellSlowerThanTheReadTimeout_IsWaitedFor()
	{
		// Arrange
		JunosLoginDevice device = new("root@router% ", readyAt: TimeSpan.FromSeconds(5));

		// Act
		await using DeviceSession session = await device.OpenAsync(readTimeout: TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal(1, device.Lines.Count(static line => line == "cli"));
	}

	[Fact]
	public async Task Open_WithoutEchoVerificationAndAnUnechoedCli_Succeeds()
	{
		// Arrange
		JunosLoginDevice device = new("root@router% ") { EchoesCli = false };

		// Act
		await using DeviceSession session = await device.OpenAsync(verifyEcho: false);

		// Assert
		Assert.Equal("output", session.StripPrompt("output\nadmin@router> "));
	}

	[Fact]
	public async Task Open_RefusedSetting_OpensAndKeepsTheReplyOutOfTheFirstCommand()
	{
		// Arrange
		JunosLoginDevice device = new("root@router% ");
		device.Replies["set cli screen-width 511"] = "syntax error.\r\n";
		device.Replies["show system uptime"] = "up 3 days\r\n";

		// Act
		await using DeviceSession session = await device.OpenAsync();
		CommandResult result = await session.SendCommandAsync("show system uptime", cancellationToken: TestSessions.Token);

		// Assert
		Assert.Contains("up 3 days", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("syntax error", result.Output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("root@router% ")]
	public async Task Open_CostsNoMoreThanTheBudgetOfTheGuide(string? shell)
	{
		// Arrange
		JunosLoginDevice device = new(shell);

		// Act
		await using DeviceSession session = await device.OpenAsync();

		// Assert
		Assert.InRange(device.Time.Elapsed, TimeSpan.Zero, TimeSpan.FromMilliseconds(1200));
	}

	[Fact]
	public async Task StartCli_AtTheCli_WritesNoCommandAndReturnsNothing()
	{
		// Arrange
		JunosLoginDevice device = new();
		await using DeviceSession session = await device.OpenAsync();
		int before = device.Transport.Writes.Count;

		// Act
		string output = await JuniperJunosDriver.StartCliAsync(session, TestSessions.Token);

		// Assert
		Assert.Empty(output);
		Assert.All(device.Lines.Skip(before), static line => Assert.Empty(line));
	}

	[Theory]
	[InlineData("[edit]\r\nroot@router# ")]
	[InlineData("{master:0}[edit interfaces]\r\nroot@router# ")]
	[InlineData("sh-5.1$ ")]
	[InlineData("admin@router% ")]
	public async Task StartCli_AtAPromptThatIsNoLoginShell_SendsNoCli(string prompt)
	{
		// Arrange
		JunosLoginDevice device = new();
		await using DeviceSession session = await device.OpenAsync();
		device.ShellPrompt = prompt;

		// Act
		string output = await JuniperJunosDriver.StartCliAsync(session, TestSessions.Token);

		// Assert
		Assert.Empty(output);
		Assert.DoesNotContain("cli", device.Lines);
	}

	[Fact]
	public async Task StartCli_InARootShell_EntersTheCli()
	{
		// Arrange
		JunosLoginDevice device = new();
		await using DeviceSession session = await device.OpenAsync();
		device.ShellPrompt = "root@router:~ # ";

		// Act
		string output = await JuniperJunosDriver.StartCliAsync(session, TestSessions.Token);

		// Assert
		Assert.EndsWith("admin@router> ", output, StringComparison.Ordinal);
		Assert.Equal(1, device.Lines.Count(static line => line == "cli"));
	}

	[Fact]
	public async Task ShellHelpers_OpenAShellAndLeaveIt()
	{
		// Arrange
		JunosLoginDevice device = new();
		await using DeviceSession session = await device.OpenAsync();

		// Act
		string entered = await JuniperJunosDriver.OpenShellAsync(session, TestSessions.Token);
		string left = await JuniperJunosDriver.CloseShellAsync(session, TestSessions.Token);

		// Assert
		Assert.EndsWith("sh-5.1$ ", entered, StringComparison.Ordinal);
		Assert.EndsWith("admin@router> ", left, StringComparison.Ordinal);
		Assert.Equal(["start shell sh", "exit"], device.Lines.TakeLast(2));
	}

	[Fact]
	public async Task CloseShell_AtTheCli_EndsInAReadFailure()
	{
		// Arrange
		JunosLoginDevice device = new();
		await using DeviceSession session = await device.OpenAsync();

		// Act / Assert
		_ = await Assert.ThrowsAnyAsync<DeviceReadException>(() => JuniperJunosDriver.CloseShellAsync(session, TestSessions.Token));
	}
}
