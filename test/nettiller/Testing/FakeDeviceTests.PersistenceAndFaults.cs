// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class FakeDeviceTests
{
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
