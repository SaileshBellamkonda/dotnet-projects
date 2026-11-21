// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the fake device: the state it models (running, candidate, commit, rollback, persistence) and the faults around a commit, driven through the character channel that a session uses, and what the device and its channel promise to the code that reads them.
/// The session protocol and the drivers that reach the device are tested in the other parts of this class.
/// </summary>
/// <remarks>
/// A test connects with <see cref="InMemoryDevice.Attach"/>, says a line with <see cref="SayAsync"/> and reads the device and the clock afterwards. Every expected text is a literal: the tests do not read the constants of the device.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FakeDeviceTests : IAsyncDisposable
{
	private readonly ManualTimeProvider _time = new();

	private readonly List<IDeviceTransport> _channels = [];

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		foreach (IDeviceTransport channel in _channels)
		{
			await channel.DisposeAsync();
		}

		await DisposeProvidersAsync();
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Writes one line and reads what the device answers: the answer is readable as soon as the write returns, so the wait only reports it.</summary>
	private static async Task<string> SayAsync(IDeviceTransport channel, string line)
	{
		await channel.WriteAsync(line + "\n", Ct);
		_ = await channel.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		return channel.ReadAvailable();
	}

	/// <summary>Connects to a device that has just been created and reads the banner off the channel.</summary>
	private (InMemoryDevice Device, IDeviceTransport Channel) Connect(string name = "lab1")
	{
		InMemoryDevice device = new(name);
		return (device, Open(device));
	}

	private IDeviceTransport Open(InMemoryDevice device)
	{
		IDeviceTransport channel = device.Attach(_time);
		_channels.Add(channel);
		_ = channel.ReadAvailable();
		return channel;
	}

	/// <summary>Connects to a new device and enters configuration mode.</summary>
	private async Task<(InMemoryDevice Device, IDeviceTransport Channel)> ConfigureAsync()
	{
		(InMemoryDevice device, IDeviceTransport channel) = Connect();
		_ = await SayAsync(channel, "configure");
		return (device, channel);
	}

	/// <summary>Stages the lines and commits them in one go on a channel that is in configuration mode.</summary>
	private static async Task CommitAsync(IDeviceTransport channel, params IEnumerable<string> lines)
	{
		foreach (string line in lines)
		{
			_ = await SayAsync(channel, line);
		}

		_ = await SayAsync(channel, "commit");
	}

	#region The dialogue

	/// <summary>
	/// Verifies that a connection starts at a banner and the prompt outside configuration mode, on a device whose configuration is empty.
	/// </summary>
	[Fact]
	public void Attach_OnANewDevice_ReadsTheBannerAndTheExecPrompt()
	{
		// Arrange
		InMemoryDevice device = new("lab1");

		// Act
		IDeviceTransport channel = device.Attach(_time);
		_channels.Add(channel);
		string banner = channel.ReadAvailable();

		// Assert
		Assert.Equal("Welcome\r\nlab1>", banner);
		Assert.Equal("lab1", device.Name);
		Assert.Empty(device.Running);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Startup);
		Assert.Empty(device.Rejected);
		Assert.Empty(device.Ports);
		Assert.Equal((0, 0, 0), (device.Commits, device.Rollbacks, device.Saves));
		Assert.False(device.AwaitsConfirmation);
		Assert.Equal(InMemoryDeviceFault.None, device.Fault);
	}

	/// <summary>
	/// Verifies that <c>configure</c>, and only that exact line, enters configuration mode, whose prompt differs from the exec prompt.
	/// </summary>
	/// <param name="line">The line the session writes.</param>
	/// <param name="prompt">The prompt that the device ends its answer with.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("configure", "lab1(cfg)#")]
	[InlineData("configure terminal", "lab1>")]
	[InlineData("Configure", "lab1>")]
	public async Task Say_Configure_EntersConfigurationModeOnlyForTheExactLine(string line, string prompt)
	{
		// Arrange
		(_, IDeviceTransport channel) = Connect();

		// Act
		string answer = await SayAsync(channel, line);

		// Assert
		Assert.Equal(line + "\r\n" + prompt, answer);
	}

	/// <summary>
	/// Verifies that a line outside configuration mode is only echoed and changes nothing, whatever it is: not a commit, a save, a rollback, an exit, a staged line or a refused one.
	/// </summary>
	/// <param name="line">The line the session writes.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("show version")]
	[InlineData("commit")]
	[InlineData("save")]
	[InlineData("rollback")]
	[InlineData("exit")]
	[InlineData("set a")]
	[InlineData("bad thing")]
	public async Task Say_OutsideConfigurationMode_OnlyEchoesTheLine(string line)
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = Connect();

		// Act
		string answer = await SayAsync(channel, line);

		// Assert
		Assert.Equal(line + "\r\nlab1>", answer);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Rejected);
		Assert.Equal((0, 0, 0), (device.Commits, device.Rollbacks, device.Saves));
	}

	/// <summary>
	/// Verifies that an empty line is answered with the prompt alone, in both modes.
	/// </summary>
	/// <param name="configure">Whether the connection is in configuration mode.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false, "lab1>")]
	[InlineData(true, "lab1(cfg)#")]
	public async Task Say_AnEmptyLine_IsAnsweredWithThePromptOnly(bool configure, string prompt)
	{
		// Arrange
		(_, IDeviceTransport channel) = Connect();
		if (configure)
		{
			_ = await SayAsync(channel, "configure");
		}

		// Act
		string answer = await SayAsync(channel, string.Empty);

		// Assert
		Assert.Equal(prompt, answer);
	}

	/// <summary>
	/// Verifies that a line that ends in a carriage return and a line feed is the same command as one that ends in a line feed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_ALineEndingInCarriageReturnAndLineFeed_IsTheSameCommand()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = Connect();

		// Act
		await channel.WriteAsync("configure\r\n", Ct);
		await channel.WriteAsync("set a\r\n", Ct);
		string answer = channel.ReadAvailable();

		// Assert
		Assert.Equal("configure\r\nlab1(cfg)#set a\r\nlab1(cfg)#", answer);
		Assert.Equal(["set a"], device.Candidate);
	}

	/// <summary>
	/// Verifies that a line entered in configuration mode is staged in the candidate, in order, and not in the running configuration.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_AConfigurationLine_IsStagedInTheCandidateAndNotRunning()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();

		// Act
		string first = await SayAsync(channel, "set a");
		_ = await SayAsync(channel, "set b");

		// Assert
		Assert.Equal("set a\r\nlab1(cfg)#", first);
		Assert.Equal(["set a", "set b"], device.Candidate);
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that a line that starts with <c>bad </c> is refused and kept apart from the candidate, and that a word that only begins with the same letters is staged like any other line.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_ALineStartingWithBad_IsRefusedAndKeptApart()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();

		// Act
		string refused = await SayAsync(channel, "bad thing");
		_ = await SayAsync(channel, "badge 5");

		// Assert
		Assert.Equal("bad thing\r\n% Error: rejected\r\nlab1(cfg)#", refused);
		Assert.Equal(["bad thing"], device.Rejected);
		Assert.Equal(["badge 5"], device.Candidate);
	}

	/// <summary>
	/// Verifies that <c>diff</c> prints the candidate and changes nothing, and prints nothing for an empty one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_Diff_PrintsTheCandidateAndChangesNothing()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		string empty = await SayAsync(channel, "diff");
		_ = await SayAsync(channel, "set a");
		_ = await SayAsync(channel, "set b");

		// Act
		string printed = await SayAsync(channel, "diff");

		// Assert
		Assert.Equal("diff\r\nlab1(cfg)#", empty);
		Assert.Equal("diff\r\nset a\r\nset b\r\nlab1(cfg)#", printed);
		Assert.Equal(["set a", "set b"], device.Candidate);
	}

	/// <summary>
	/// Verifies that <c>discard</c> empties the candidate and stays in configuration mode.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_Discard_EmptiesTheCandidateAndStaysInConfigurationMode()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");

		// Act
		string answer = await SayAsync(channel, "discard");

		// Assert
		Assert.Equal("discard\r\nlab1(cfg)#", answer);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that <c>exit</c> and <c>end</c> leave configuration mode and keep the candidate, which is still there when the connection enters configuration mode again.
	/// </summary>
	/// <param name="leave">The command that leaves configuration mode.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("exit")]
	[InlineData("end")]
	public async Task Say_ExitOrEnd_LeavesConfigurationModeAndKeepsTheCandidate(string leave)
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");

		// Act
		string left = await SayAsync(channel, leave);
		string diff = await SayAsync(channel, "configure") + await SayAsync(channel, "diff");

		// Assert
		Assert.Equal(leave + "\r\nlab1>", left);
		Assert.Equal(["set a"], device.Candidate);
		Assert.Equal("configure\r\nlab1(cfg)#diff\r\nset a\r\nlab1(cfg)#", diff);
	}

	/// <summary>
	/// Verifies that <c>exit discard</c> leaves configuration mode and empties the candidate.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_ExitDiscard_LeavesConfigurationModeAndEmptiesTheCandidate()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");

		// Act
		string answer = await SayAsync(channel, "exit discard");

		// Assert
		Assert.Equal("exit discard\r\nlab1>", answer);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that the mode belongs to the connection and the candidate to the device: a second connection starts outside configuration mode and sees what the first one staged, and the first one stays in configuration mode.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Attach_ASecondConnection_StartsOutsideConfigurationModeAndSharesTheCandidate()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport first) = await ConfigureAsync();
		_ = await SayAsync(first, "set a");
		IDeviceTransport second = device.Attach(_time);
		_channels.Add(second);

		// Act
		string banner = second.ReadAvailable();
		string diff = await SayAsync(second, "configure") + await SayAsync(second, "diff");
		string firstPrompt = await SayAsync(first, string.Empty);

		// Assert
		Assert.Equal("Welcome\r\nlab1>", banner);
		Assert.Equal("configure\r\nlab1(cfg)#diff\r\nset a\r\nlab1(cfg)#", diff);
		Assert.Equal("lab1(cfg)#", firstPrompt);
	}

	#endregion

	#region Commit

	/// <summary>
	/// Verifies that a commit moves the whole candidate to the end of the running configuration, in order, empties the candidate, counts the commit and answers it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Commit_WithAStagedCandidate_MovesItToTheEndOfTheRunningConfiguration()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");
		_ = await SayAsync(channel, "set b");

		// Act
		string first = await SayAsync(channel, "commit");
		_ = await SayAsync(channel, "set c");
		_ = await SayAsync(channel, "commit");

		// Assert
		Assert.Equal("commit\r\ncommit complete\r\nlab1(cfg)#", first);
		Assert.Equal(["set a", "set b", "set c"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.Equal(2, device.Commits);
	}

	/// <summary>
	/// Verifies that a commit of an empty candidate is a commit all the same: it is counted and answered, changes no line, and can be rolled back.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Commit_WithNoCandidate_IsCountedAndChangesNoLine()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();

		// Act
		string answer = await SayAsync(channel, "commit");
		string rolledBack = await SayAsync(channel, "rollback");

		// Assert
		Assert.Equal("commit\r\ncommit complete\r\nlab1(cfg)#", answer);
		Assert.Equal("rollback\r\nrollback complete\r\nlab1(cfg)#", rolledBack);
		Assert.Equal((1, 1), (device.Commits, device.Rollbacks));
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that a line that only begins with the word <c>commit</c> is staged like any other line and is not a commit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_ALineBeginningWithCommitAsAWord_IsStagedAndNotACommit()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();

		// Act
		string answer = await SayAsync(channel, "commitment 5");

		// Assert
		Assert.Equal("commitment 5\r\nlab1(cfg)#", answer);
		Assert.Equal(["commitment 5"], device.Candidate);
		Assert.Equal(0, device.Commits);
	}

	/// <summary>
	/// Verifies that <c>commit check</c> answers and changes nothing: the candidate stays, nothing is counted, and no fault applies to it.
	/// </summary>
	/// <param name="fault">The fault that is set on the device while the check runs.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(InMemoryDeviceFault.None)]
	[InlineData(InMemoryDeviceFault.DropBeforeCommit)]
	[InlineData(InMemoryDeviceFault.DropAfterCommit)]
	public async Task CommitCheck_WhateverFaultIsSet_AnswersAndChangesNothing(InMemoryDeviceFault fault)
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");
		device.Fault = fault;

		// Act
		string answer = await SayAsync(channel, "commit check");

		// Assert
		Assert.Equal("commit check\r\ncheck ok\r\nlab1(cfg)#", answer);
		Assert.Equal(["set a"], device.Candidate);
		Assert.Empty(device.Running);
		Assert.Equal(0, device.Commits);
		Assert.True(channel.IsAlive);
	}

	/// <summary>
	/// Verifies that a commit with an option that the device does not know is answered with an error and changes nothing, however the option is spelled.
	/// </summary>
	/// <param name="line">The commit line.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("commit now")]
	[InlineData("commit comment x")]
	[InlineData("commit confirmed")]
	[InlineData("commit  checks")]
	public async Task Commit_WithAnUnknownOption_IsAnsweredWithAnErrorAndChangesNothing(string line)
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");

		// Act
		string answer = await SayAsync(channel, line);

		// Assert
		Assert.Equal(line + "\r\n% Error: unknown commit option\r\nlab1(cfg)#", answer);
		Assert.Equal(["set a"], device.Candidate);
		Assert.Equal(0, device.Commits);
		Assert.False(device.AwaitsConfirmation);
	}

	/// <summary>
	/// Verifies that a commit that is confirmed within a time that is not a whole number of minutes of at least one is answered with an error and changes nothing.
	/// </summary>
	/// <param name="minutes">The text after <c>commit confirmed</c>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("x")]
	[InlineData("0")]
	[InlineData("-5")]
	[InlineData("1.5")]
	[InlineData("99999999999")]
	[InlineData("5 6")]
	[InlineData("+5")]
	[InlineData(" 5")]
	[InlineData("1,5")]
	[InlineData("1e1")]
	[InlineData("a")]
	[InlineData("\u0665")]
	[InlineData("5_0")]
	[InlineData("2147483648")]
	public async Task Commit_ConfirmedWithAnInvalidTime_IsAnsweredWithAnErrorAndChangesNothing(string minutes)
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");

		// Act
		string answer = await SayAsync(channel, "commit confirmed " + minutes);

		// Assert
		Assert.Equal("commit confirmed " + minutes + "\r\n% Error: confirm time\r\nlab1(cfg)#", answer);
		Assert.Equal(["set a"], device.Candidate);
		Assert.Equal(0, device.Commits);
		Assert.False(device.AwaitsConfirmation);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a time with leading zeros and a line with a space after the time are read as whole minutes: the commit is applied, waits for five minutes and is rolled back when they are over.
	/// </summary>
	/// <param name="minutes">The text after <c>commit confirmed</c>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("05")]
	[InlineData("5 ")]
	public async Task Commit_ConfirmedWithALeadingZeroOrATrailingSpace_IsReadAsFiveMinutes(string minutes)
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");

		// Act
		string answer = await SayAsync(channel, "commit confirmed " + minutes);
		_time.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));
		(bool waits, IReadOnlyList<string> running) = (device.AwaitsConfirmation, device.Running);
		_time.Advance(TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal("commit confirmed " + minutes + "\r\ncommit complete\r\nlab1(cfg)#", answer);
		Assert.True(waits);
		Assert.Equal(["set a"], running);
		Assert.False(device.AwaitsConfirmation);
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that a commit line whose option is not valid is answered with the error of the option, whatever fault is set: the fault belongs to a commit that the device accepts, so the error comes first, the connection stays open and nothing is applied.
	/// </summary>
	/// <param name="fault">The fault that is set on the device.</param>
	/// <param name="line">The commit line with the invalid option.</param>
	/// <param name="error">The error text that the device answers with.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(InMemoryDeviceFault.DropBeforeCommit, "commit now", "% Error: unknown commit option")]
	[InlineData(InMemoryDeviceFault.DropBeforeCommit, "commit confirmed x", "% Error: confirm time")]
	[InlineData(InMemoryDeviceFault.DropAfterCommit, "commit now", "% Error: unknown commit option")]
	[InlineData(InMemoryDeviceFault.DropAfterCommit, "commit confirmed x", "% Error: confirm time")]
	public async Task Commit_WithAnInvalidOptionWhileAFaultIsSet_IsAnsweredWithTheErrorAndNotFaulted(InMemoryDeviceFault fault, string line, string error)
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");
		device.Fault = fault;

		// Act
		string answer = await SayAsync(channel, line);

		// Assert
		Assert.Equal(line + "\r\n" + error + "\r\nlab1(cfg)#", answer);
		Assert.True(channel.IsAlive);
		Assert.Equal(["set a"], device.Candidate);
		Assert.Equal(0, device.Commits);
	}

	#endregion

	#region Rollback

	/// <summary>
	/// Verifies that a rollback puts the running configuration back as it was before the last commit, one commit at a time, leaves the candidate alone, and refuses when there is nothing to roll back.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Rollback_PutsBackTheRunningConfigurationOfBeforeTheLastCommitOneAtATime()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		await CommitAsync(channel, "set a");
		await CommitAsync(channel, "set b");
		_ = await SayAsync(channel, "set c");

		// Act
		string first = await SayAsync(channel, "rollback");
		IReadOnlyList<string> afterFirst = device.Running;
		_ = await SayAsync(channel, "rollback");
		IReadOnlyList<string> afterSecond = device.Running;
		string third = await SayAsync(channel, "rollback");

		// Assert
		Assert.Equal("rollback\r\nrollback complete\r\nlab1(cfg)#", first);
		Assert.Equal(["set a"], afterFirst);
		Assert.Empty(afterSecond);
		Assert.Equal("rollback\r\n% Error: nothing to roll back\r\nlab1(cfg)#", third);
		Assert.Equal(["set c"], device.Candidate);
		Assert.Equal((2, 2), (device.Commits, device.Rollbacks));
	}

	/// <summary>
	/// Verifies that a commit after a rollback starts from the configuration the rollback restored, and that the rollback that follows it undoes only that commit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Rollback_ThenCommit_BuildsOnTheRestoredConfiguration()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		await CommitAsync(channel, "set a");
		await CommitAsync(channel, "set b");
		_ = await SayAsync(channel, "rollback");

		// Act
		await CommitAsync(channel, "set c");
		IReadOnlyList<string> committed = device.Running;
		_ = await SayAsync(channel, "rollback");

		// Assert
		Assert.Equal(["set a", "set c"], committed);
		Assert.Equal(["set a"], device.Running);
	}

	#endregion

	#region Commit confirmed

	/// <summary>
	/// Verifies that a commit that is confirmed within N minutes is applied at once, waits on the clock, and is rolled back by the device exactly when the N minutes are over, with no timer left behind.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitConfirmed_NotConfirmedInTime_IsRolledBackWhenTheMinutesAreOver()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");

		// Act
		string answer = await SayAsync(channel, "commit confirmed 5");
		(bool waitsAtOnce, int timersAtOnce, IReadOnlyList<string> runningAtOnce) = (device.AwaitsConfirmation, _time.LiveTimerCount, device.Running);
		_time.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));
		(bool waitsBefore, IReadOnlyList<string> runningBefore) = (device.AwaitsConfirmation, device.Running);
		_time.Advance(TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal("commit confirmed 5\r\ncommit complete\r\nlab1(cfg)#", answer);
		Assert.True(waitsAtOnce);
		Assert.Equal(1, timersAtOnce);
		Assert.Equal(["set a"], runningAtOnce);
		Assert.True(waitsBefore);
		Assert.Equal(["set a"], runningBefore);
		Assert.False(device.AwaitsConfirmation);
		Assert.Empty(device.Running);
		Assert.Equal((1, 1), (device.Commits, device.Rollbacks));
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that the rollback of a commit that was not confirmed undoes that commit only: what an earlier commit applied stays.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitConfirmed_RolledBack_KeepsWhatAnEarlierCommitApplied()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		await CommitAsync(channel, "set a");
		_ = await SayAsync(channel, "set b");
		_ = await SayAsync(channel, "commit confirmed 1");

		// Act
		_time.Advance(TimeSpan.FromMinutes(1));

		// Assert
		Assert.Equal(["set a"], device.Running);
		Assert.Equal(1, device.Rollbacks);
	}

	/// <summary>
	/// Verifies that a plain commit confirms a commit that waits: the change stays however long the clock runs, the wait ends and its timer is released.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitConfirmed_ThenACommit_ConfirmsTheChange()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");
		_ = await SayAsync(channel, "commit confirmed 5");

		// Act
		_ = await SayAsync(channel, "commit");
		(bool waits, int timers) = (device.AwaitsConfirmation, _time.LiveTimerCount);
		_time.Advance(TimeSpan.FromMinutes(30));

		// Assert
		Assert.False(waits);
		Assert.Equal(0, timers);
		Assert.Equal(["set a"], device.Running);
		Assert.Equal((2, 0), (device.Commits, device.Rollbacks));
	}

	/// <summary>
	/// Verifies that a rollback by command ends the wait of a commit that waits: the change is undone once, and the clock undoes nothing more.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitConfirmed_ThenARollback_EndsTheWait()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		await CommitAsync(channel, "set a");
		_ = await SayAsync(channel, "set b");
		_ = await SayAsync(channel, "commit confirmed 5");

		// Act
		_ = await SayAsync(channel, "rollback");
		(bool waits, int timers) = (device.AwaitsConfirmation, _time.LiveTimerCount);
		_time.Advance(TimeSpan.FromMinutes(30));

		// Assert
		Assert.False(waits);
		Assert.Equal(0, timers);
		Assert.Equal(["set a"], device.Running);
		Assert.Equal(1, device.Rollbacks);
	}

	/// <summary>
	/// Verifies that a second confirmed commit takes over the wait of the first: one timer is left, it runs for the minutes of the second, and it rolls back once, to the state the first commit left.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitConfirmed_ThenAnotherConfirmedCommit_TakesOverTheWait()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");
		_ = await SayAsync(channel, "commit confirmed 10");
		_ = await SayAsync(channel, "set b");
		_ = await SayAsync(channel, "commit confirmed 3");

		// Act
		int timers = _time.LiveTimerCount;
		_time.Advance(TimeSpan.FromMinutes(3));
		(IReadOnlyList<string> afterSecond, int rollbacksAfterSecond) = (device.Running, device.Rollbacks);
		_time.Advance(TimeSpan.FromMinutes(30));

		// Assert
		Assert.Equal(1, timers);
		Assert.Equal(["set a"], afterSecond);
		Assert.Equal(1, rollbacksAfterSecond);
		Assert.Equal(["set a"], device.Running);
		Assert.Equal(1, device.Rollbacks);
	}

	#endregion

	#region Persistence

	/// <summary>
	/// Verifies that a save copies the running configuration to the startup configuration, replaces what was saved before instead of adding to it, and leaves the candidate and what is committed afterwards out of it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Save_CopiesTheRunningConfigurationToTheStartupConfiguration()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		await CommitAsync(channel, "set a");
		_ = await SayAsync(channel, "set staged");

		// Act
		string answer = await SayAsync(channel, "save");
		IReadOnlyList<string> afterFirst = device.Startup;
		await CommitAsync(channel, "set b");
		IReadOnlyList<string> beforeSecond = device.Startup;
		_ = await SayAsync(channel, "save");

		// Assert
		Assert.Equal("save\r\nlab1(cfg)#", answer);
		Assert.Equal(["set a"], afterFirst);
		Assert.Equal(["set a"], beforeSecond);
		Assert.Equal(["set a", "set staged", "set b"], device.Startup);
		Assert.Equal(2, device.Saves);
	}

	/// <summary>
	/// Verifies that a reload puts the startup configuration in force, drops what was not saved and the rollback history, ends the wait of a confirmed commit, and closes the connections, and that the counters are not part of what it resets.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Reload_PutsTheStartupConfigurationInForceAndClosesTheConnections()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		await CommitAsync(channel, "set a");
		_ = await SayAsync(channel, "save");
		await CommitAsync(channel, "set b");
		_ = await SayAsync(channel, "set c");
		_ = await SayAsync(channel, "commit confirmed 5");
		_ = await SayAsync(channel, "set d");
		_ = await SayAsync(channel, "bad e");
		device.Fault = InMemoryDeviceFault.DropAfterCommit;

		// Act
		device.Reload();
		_time.Advance(TimeSpan.FromMinutes(30));
		IDeviceTransport again = Open(device);
		string rollback = await SayAsync(again, "configure") + await SayAsync(again, "rollback");

		// Assert
		Assert.Equal(["set a"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.False(channel.IsAlive);
		Assert.False(device.AwaitsConfirmation);
		Assert.Equal(0, _time.LiveTimerCount);
		Assert.Equal("configure\r\nlab1(cfg)#rollback\r\n% Error: nothing to roll back\r\nlab1(cfg)#", rollback);
		Assert.Equal(["set a"], device.Startup);
		Assert.Equal((3, 0, 1), (device.Commits, device.Rollbacks, device.Saves));
		Assert.Equal(["bad e"], device.Rejected);
		Assert.Equal(InMemoryDeviceFault.DropAfterCommit, device.Fault);
	}

	/// <summary>
	/// Verifies that a device that never saved comes back from a reload with an empty configuration.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Reload_OfADeviceThatNeverSaved_ComesBackEmpty()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		await CommitAsync(channel, "set a");

		// Act
		device.Reload();

		// Assert
		Assert.Empty(device.Running);
		Assert.Empty(device.Startup);
	}

	/// <summary>
	/// Verifies that a snapshot that one of the list properties returned is a copy: what the device does afterwards (a refused line, a commit, a save) does not change it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task StateProperties_ReadBeforeLaterCommands_AreCopiesThatTheCommandsDoNotReach()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");
		IReadOnlyList<string> candidate = device.Candidate;
		IReadOnlyList<string> running = device.Running;
		IReadOnlyList<string> startup = device.Startup;
		IReadOnlyList<string> rejected = device.Rejected;

		// Act
		_ = await SayAsync(channel, "bad zzz");
		_ = await SayAsync(channel, "commit");
		_ = await SayAsync(channel, "save");

		// Assert
		Assert.Equal(["set a"], candidate);
		Assert.Empty(running);
		Assert.Empty(startup);
		Assert.Empty(rejected);
		Assert.Equal(["bad zzz"], device.Rejected);
	}

	#endregion

	#region Faults

	/// <summary>
	/// Verifies that a device that drops before the commit applies nothing: the commit is only echoed, every connection is closed, the candidate and the running configuration are as they were and nothing is counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Fault_DropBeforeCommit_AppliesNothingAndClosesEveryConnection()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		IDeviceTransport other = Open(device);
		_ = await SayAsync(channel, "set a");
		device.Fault = InMemoryDeviceFault.DropBeforeCommit;

		// Act
		string answer = await SayAsync(channel, "commit");

		// Assert
		Assert.Equal("commit\r\n", answer);
		Assert.Equal(["set a"], device.Candidate);
		Assert.Empty(device.Running);
		Assert.Equal(0, device.Commits);
		Assert.False(channel.IsAlive);
		Assert.False(other.IsAlive);
	}

	/// <summary>
	/// Verifies that a device that drops after the commit has applied it: the candidate is running, the commit is counted, the answer was never sent, and every connection is closed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Fault_DropAfterCommit_AppliesTheCommitAndClosesEveryConnection()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		IDeviceTransport other = Open(device);
		_ = await SayAsync(channel, "set a");
		device.Fault = InMemoryDeviceFault.DropAfterCommit;

		// Act
		string answer = await SayAsync(channel, "commit");

		// Assert
		Assert.Equal("commit\r\n", answer);
		Assert.Equal(["set a"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.Equal(1, device.Commits);
		Assert.False(channel.IsAlive);
		Assert.False(other.IsAlive);
	}

	/// <summary>
	/// Verifies that a fault applies to a commit that is confirmed too, and that it leaves the wait for the confirmation as the commit left it: a commit that was applied waits, one that was not does not.
	/// </summary>
	/// <param name="fault">The fault that is set.</param>
	/// <param name="applied">Whether the commit is applied before the fault.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(InMemoryDeviceFault.DropBeforeCommit, false)]
	[InlineData(InMemoryDeviceFault.DropAfterCommit, true)]
	public async Task Fault_OnAConfirmedCommit_LeavesTheWaitAsTheCommitLeftIt(InMemoryDeviceFault fault, bool applied)
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");
		device.Fault = fault;

		// Act
		_ = await SayAsync(channel, "commit confirmed 5");
		bool waits = device.AwaitsConfirmation;
		_time.Advance(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(applied, waits);
		Assert.Empty(device.Running);
		Assert.Equal(applied ? 1 : 0, device.Rollbacks);
		Assert.False(device.AwaitsConfirmation);
	}

	/// <summary>
	/// Verifies that a fault is a state of the device and not of one commit: every commit is faulted while it is set, the device is intact in between, and a healthy device applies the candidate that the faults left staged.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Fault_WhileSet_AppliesToEveryCommitAndTheDeviceStaysIntact()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport first) = await ConfigureAsync();
		_ = await SayAsync(first, "set a");
		device.Fault = InMemoryDeviceFault.DropBeforeCommit;
		_ = await SayAsync(first, "commit");
		IDeviceTransport second = Open(device);
		_ = await SayAsync(second, "configure");

		// Act
		string secondAnswer = await SayAsync(second, "commit");
		device.Fault = InMemoryDeviceFault.None;
		IDeviceTransport third = Open(device);
		_ = await SayAsync(third, "configure");
		string thirdAnswer = await SayAsync(third, "commit");

		// Assert
		Assert.Equal("commit\r\n", secondAnswer);
		Assert.Equal("commit\r\ncommit complete\r\nlab1(cfg)#", thirdAnswer);
		Assert.Equal(["set a"], device.Running);
		Assert.Equal(1, device.Commits);
	}

	/// <summary>
	/// Verifies that a fault that is not one of the faults of the device is refused and the fault that was set stays.
	/// </summary>
	[Fact]
	public void Fault_SetToAValueThatIsNotAFault_IsRefused()
	{
		// Arrange
		InMemoryDevice device = new("lab1") { Fault = InMemoryDeviceFault.DropAfterCommit };

		// Act
		ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(() => device.Fault = (InMemoryDeviceFault)99);

		// Assert
		Assert.Equal("value", failure.ParamName);
		Assert.Equal(InMemoryDeviceFault.DropAfterCommit, device.Fault);
	}

	#endregion
}
