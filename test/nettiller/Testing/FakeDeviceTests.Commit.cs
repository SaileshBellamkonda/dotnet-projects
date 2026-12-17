// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class FakeDeviceTests
{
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
}
