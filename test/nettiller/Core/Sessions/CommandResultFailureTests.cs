// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the failure rule and the times of a <see cref="CommandResult"/>: the texts of <see cref="CommandOptions.FailedWhenContains"/> that mark a reply as failed, the times that the session clock gives
/// <see cref="CommandResult.StartedAt"/> and <see cref="CommandResult.FinishedAt"/>, the end of a batch at the first failed result (<see cref="CommandOptions.StopOnFailed"/>), and the validation of the texts.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommandResultFailureTests
{
	private const string INVALID_INPUT = "% Invalid input";

	private static readonly DateTimeOffset _clockStart = new(2030, 5, 6, 7, 8, 9, TimeSpan.Zero);

	private static readonly string[] _batch = ["uname -r", "ip link show eth9", "whoami"];

	private readonly ManualTimeProvider _time = new(_clockStart);

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device)> OpenIosAsync()
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time));
		return (session, transport, device);
	}

	#region The failure texts

	/// <summary>
	/// Verifies that a reply that contains a listed text comes back as a failed result that names the text, and that nothing is thrown.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheReplyContainsAFailureText_SetsFailedAndFailureMatchWithoutThrowing()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		CommandResult result = await session.SendCommandAsync("show bogus", new CommandOptions { FailedWhenContains = [INVALID_INPUT] }, Ct);

		// Assert
		Assert.True(result.Failed);
		Assert.Equal(INVALID_INPUT, result.FailureMatch);
		Assert.Equal("% Invalid input detected at '^' marker.", result.Output);
	}

	/// <summary>
	/// Verifies that a reply that contains none of the listed texts is not failed and names no text.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheReplyContainsNoFailureText_IsNotFailed()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", new CommandOptions { FailedWhenContains = [INVALID_INPUT, "% Ambiguous"] }, Ct);

		// Assert
		Assert.False(result.Failed);
		Assert.Null(result.FailureMatch);
		Assert.Equal("12:00:00 UTC", result.Output);
	}

	/// <summary>
	/// Verifies that without listed texts, as none and as an empty list, no reply is failed, even one that is an error text.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutFailureTexts_NeverFailsTheResult()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		CommandResult byDefault = await session.SendCommandAsync("show bogus", null, Ct);
		CommandResult withNone = await session.SendCommandAsync("show bogus", new CommandOptions { FailedWhenContains = null }, Ct);
		CommandResult withEmptyList = await session.SendCommandAsync("show bogus", new CommandOptions { FailedWhenContains = [] }, Ct);

		// Assert
		Assert.All([byDefault, withNone, withEmptyList], static result =>
		{
			Assert.False(result.Failed);
			Assert.Null(result.FailureMatch);
			Assert.Contains(INVALID_INPUT, result.Output, StringComparison.Ordinal);
		});
	}

	/// <summary>
	/// Verifies that the comparison is ordinal: a text that differs in case does not match.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ComparesOrdinally_SoADifferentCaseDoesNotMatch()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		CommandResult lower = await session.SendCommandAsync("show bogus", new CommandOptions { FailedWhenContains = ["% invalid input"] }, Ct);
		CommandResult exact = await session.SendCommandAsync("show bogus", new CommandOptions { FailedWhenContains = ["% invalid input", INVALID_INPUT] }, Ct);

		// Assert
		Assert.False(lower.Failed);
		Assert.Null(lower.FailureMatch);
		Assert.True(exact.Failed);
		Assert.Equal(INVALID_INPUT, exact.FailureMatch);
	}

	/// <summary>
	/// Verifies that when the reply contains several of the listed texts, the first one in list order is reported, not the first one in the output.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenSeveralTextsMatch_ReportsTheFirstOneInListOrder()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show twice"] = ["% Ambiguous command", "% Invalid input"];

		// Act
		CommandResult result = await session.SendCommandAsync("show twice", new CommandOptions { FailedWhenContains = [INVALID_INPUT, "% Ambiguous"] }, Ct);

		// Assert
		Assert.True(result.Failed);
		Assert.Equal(INVALID_INPUT, result.FailureMatch);
	}

	/// <summary>
	/// Verifies that the echo of the command is not part of the text that is searched, so a command whose own text holds a listed word does not fail itself.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_DoesNotSearchTheEchoOfTheCommand()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show error-counters"] = ["all counters are zero"];

		// Act
		CommandResult result = await session.SendCommandAsync("show error-counters", new CommandOptions { FailedWhenContains = ["error"] }, Ct);

		// Assert
		Assert.False(result.Failed);
		Assert.Null(result.FailureMatch);
	}

	/// <summary>
	/// Verifies the documented consequence of keeping the echo: the text that is searched is the output as returned, so the echo is part of it.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithTheEchoKept_SearchesTheEchoToo()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show error-counters"] = ["all counters are zero"];

		// Act
		CommandResult result = await session.SendCommandAsync("show error-counters", new CommandOptions { FailedWhenContains = ["error"], StripCommandEcho = false }, Ct);

		// Assert
		Assert.True(result.Failed);
		Assert.Equal("error", result.FailureMatch);
	}

	/// <summary>
	/// Verifies that the quiet-period read applies the same rule.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_InTimingMode_AppliesTheSameRule()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		CommandResult failed = await session.SendCommandAsync("show bogus", new CommandOptions { ReadUntilQuiet = true, FailedWhenContains = [INVALID_INPUT] }, Ct);
		CommandResult passed = await session.SendCommandAsync("show clock", new CommandOptions { ReadUntilQuiet = true, FailedWhenContains = [INVALID_INPUT] }, Ct);

		// Assert
		Assert.True(failed.Failed);
		Assert.Equal(INVALID_INPUT, failed.FailureMatch);
		Assert.False(passed.Failed);
		Assert.Null(passed.FailureMatch);
	}

	/// <summary>
	/// Verifies that a failed reply does not make the parser raise: the parser does not run on it, so a caller that asks for a parsing error to be raised still gets the failed result, while a reply that did not
	/// fail still raises as before.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithThrowOnParseError_DoesNotThrowForAFailedReply()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		CommandOptions options = new() { ParseOutput = true, ThrowOnParseError = true, FailedWhenContains = [INVALID_INPUT] };

		// Act
		CommandResult failed = await session.SendCommandAsync("show bogus", options, Ct);
		_ = await Assert.ThrowsAsync<DeviceReadException>(() => session.SendCommandAsync("show clock", options, Ct));

		// Assert
		Assert.True(failed.Failed);
		Assert.Null(failed.Parsed);
		Assert.Null(failed.ParseError);
	}

	#endregion

	#region The times

	/// <summary>
	/// Verifies that the times of a command come from the clock of the session: the start is the time at which the call began, the finish is the time at which the reply was complete, and the duration is the
	/// difference.
	/// </summary>
	/// <param name="readUntilQuiet">Whether the command is read by quiet period instead of by prompt.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_StartedAtAndFinishedAtComeFromTheSessionClock(bool readUntilQuiet)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show slow\n", [new ScriptChunk("show slow\r\nfirst part\r\n"), new ScriptChunk("last part\r\nrouter#", TimeSpan.FromMilliseconds(250))]);
		DateTimeOffset before = _time.GetUtcNow();

		// Act
		CommandResult result = await session.SendCommandAsync("show slow", new CommandOptions { ReadUntilQuiet = readUntilQuiet, QuietPeriod = TimeSpan.FromMilliseconds(500) }, Ct);
		DateTimeOffset after = _time.GetUtcNow();

		// Assert
		Assert.Equal(before, result.StartedAt);
		Assert.Equal(after, result.FinishedAt);
		Assert.True(result.Duration >= TimeSpan.FromMilliseconds(250));
		Assert.Equal(result.Duration, result.FinishedAt - result.StartedAt);
		Assert.Equal(TimeSpan.Zero, result.StartedAt.Offset);
	}

	/// <summary>
	/// Verifies that a result that is built by hand, as a test double does, has no times and no failure unless the builder sets them.
	/// </summary>
	[Fact]
	public void New_CommandResult_HasNoFailureAndDefaultTimes()
	{
		// Act
		CommandResult result = new() { Command = "show clock", Output = "12:00:00 UTC" };

		// Assert
		Assert.False(result.Failed);
		Assert.Null(result.FailureMatch);
		Assert.Equal(default, result.StartedAt);
		Assert.Equal(default, result.FinishedAt);
	}

	#endregion

	#region A batch

	private static void ConfigureBatchDevice(LinuxShellScript shell)
	{
		shell.Outputs["uname -r"] = ["6.8.0-generic"];
		shell.Outputs["ip link show eth9"] = ["Device \"eth9\" does not exist."];
		shell.Outputs["whoami"] = ["netops"];
	}

	/// <summary>
	/// Verifies that a batch with <see cref="CommandOptions.StopOnFailed"/> ends at the first failed result: the results so far are returned, the failed one last, and the later commands are never written.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_WithStopOnFailed_EndsAtTheFirstFailedResultAndReturnsTheResultsSoFar()
	{
		// Arrange
		using ClientRig rig = new();
		rig.Transports.ConfigureLinux = ConfigureBatchDevice;

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(ClientRig.Target, _batch, new CommandOptions { FailedWhenContains = ["does not exist"], StopOnFailed = true }, Ct);

		// Assert
		Assert.Equal(["uname -r", "ip link show eth9"], results.Select(static result => result.Command));
		Assert.Equal([false, true], results.Select(static result => result.Failed));
		Assert.Equal("does not exist", results[1].FailureMatch);
		Assert.Equal("6.8.0-generic", results[0].Output);
		IReadOnlyList<string> writes = Assert.Single(rig.Transports.Transports).Writes;
		Assert.Contains("ip link show eth9\n", writes);
		Assert.DoesNotContain("whoami\n", writes);
		Assert.Single(rig.Leases.Requests);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a batch without <see cref="CommandOptions.StopOnFailed"/> sends every command and marks the failed ones.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_WithoutStopOnFailed_SendsEveryCommandAndMarksTheFailedOnes()
	{
		// Arrange
		using ClientRig rig = new();
		rig.Transports.ConfigureLinux = ConfigureBatchDevice;

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(ClientRig.Target, _batch, new CommandOptions { FailedWhenContains = ["does not exist"] }, Ct);

		// Assert
		Assert.Equal(_batch, results.Select(static result => result.Command));
		Assert.Equal([false, true, false], results.Select(static result => result.Failed));
		Assert.Equal("netops", results[2].Output);
	}

	/// <summary>
	/// Verifies that a batch with <see cref="CommandOptions.StopOnFailed"/> in which nothing fails returns one result per command.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_WithStopOnFailedAndNoFailure_ReturnsEveryResult()
	{
		// Arrange
		using ClientRig rig = new();
		rig.Transports.ConfigureLinux = ConfigureBatchDevice;

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(ClientRig.Target, ["uname -r", "whoami"], new CommandOptions { FailedWhenContains = ["does not exist"], StopOnFailed = true }, Ct);

		// Assert
		Assert.Equal(["uname -r", "whoami"], results.Select(static result => result.Command));
		Assert.All(results, static result => Assert.False(result.Failed));
	}

	/// <summary>
	/// Verifies that a batch whose first command fails returns that one result and sends nothing more.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_WhenTheFirstCommandFails_ReturnsOnlyIt()
	{
		// Arrange
		using ClientRig rig = new();
		rig.Transports.ConfigureLinux = ConfigureBatchDevice;

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(ClientRig.Target, ["ip link show eth9", "uname -r"], new CommandOptions { FailedWhenContains = ["does not exist"], StopOnFailed = true }, Ct);

		// Assert
		CommandResult only = Assert.Single(results);
		Assert.True(only.Failed);
		Assert.DoesNotContain("uname -r\n", Assert.Single(rig.Transports.Transports).Writes);
	}

	/// <summary>
	/// Verifies that <see cref="CommandOptions.StopOnFailed"/> without texts that can fail a result changes nothing, and that a single command ignores it.
	/// </summary>
	[Fact]
	public async Task StopOnFailed_WithoutFailureTexts_OrForASingleCommand_ChangesNothing()
	{
		// Arrange
		using ClientRig rig = new();
		rig.Transports.ConfigureLinux = ConfigureBatchDevice;

		// Act
		IReadOnlyList<CommandResult> batch = await rig.Client.SendCommandsAsync(ClientRig.Target, _batch, new CommandOptions { StopOnFailed = true }, Ct);
		CommandResult single = await rig.Client.SendCommandAsync(ClientRig.Target, "ip link show eth9", new CommandOptions { FailedWhenContains = ["does not exist"], StopOnFailed = true }, Ct);

		// Assert
		Assert.Equal(3, batch.Count);
		Assert.True(single.Failed);
	}

	#endregion

	#region Validation

	/// <summary>
	/// Verifies that an empty text is refused where it is set, also through a <c>with</c> expression, and that the exception names the property.
	/// </summary>
	[Fact]
	public void FailedWhenContains_WithAnEmptyText_ThrowsNamingTheProperty()
	{
		// Arrange
		CommandOptions valid = new() { FailedWhenContains = [INVALID_INPUT] };

		// Act
		ArgumentException fromInit = Assert.Throws<ArgumentException>(() => new CommandOptions { FailedWhenContains = [INVALID_INPUT, string.Empty] });
		ArgumentException fromWith = Assert.Throws<ArgumentException>(() => valid with { FailedWhenContains = [string.Empty] });

		// Assert
		Assert.Equal("FailedWhenContains", fromInit.ParamName);
		Assert.Equal("FailedWhenContains", fromWith.ParamName);
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> text is refused and that the exception names the property.
	/// </summary>
	[Fact]
	public void FailedWhenContains_WithANullText_ThrowsNamingTheProperty()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => new CommandOptions { FailedWhenContains = [INVALID_INPUT, null!] });

		// Assert
		Assert.Equal("FailedWhenContains", exception.ParamName);
	}

	/// <summary>
	/// Verifies what stays allowed: no list, an empty list and a list of non-empty texts, which is read back as it was set.
	/// </summary>
	[Fact]
	public void FailedWhenContains_WhenNullEmptyOrFilled_IsKept()
	{
		// Act
		CommandOptions none = new();
		CommandOptions empty = new() { FailedWhenContains = [] };
		CommandOptions filled = new() { FailedWhenContains = [INVALID_INPUT, "% Ambiguous"] };

		// Assert
		Assert.Null(none.FailedWhenContains);
		Assert.Empty(empty.FailedWhenContains!);
		Assert.Equal([INVALID_INPUT, "% Ambiguous"], filled.FailedWhenContains);
	}

	/// <summary>
	/// Verifies that the list is copied when it is set, so a change to the list that was passed in cannot bring an empty text past the check.
	/// </summary>
	[Fact]
	public void FailedWhenContains_IsCopiedWhenSet()
	{
		// Arrange
		List<string> texts = [INVALID_INPUT];
		CommandOptions options = new() { FailedWhenContains = texts };

		// Act
		texts.Add(string.Empty);
		texts[0] = "changed";

		// Assert
		Assert.Equal([INVALID_INPUT], options.FailedWhenContains);
	}

	#endregion
}
