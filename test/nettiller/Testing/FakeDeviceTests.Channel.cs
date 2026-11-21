// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The part of the tests of the fake device that is about its channel and its construction: what a connection promises to the session that drives it, how it uses the manual clock, and what the constructor and the connection method refuse.
/// </summary>
public sealed partial class FakeDeviceTests
{
	#region Channel

	/// <summary>
	/// Verifies that a connection is alive until it is disposed, that disposing it changes nothing on the device or on another connection, and that writing to it afterwards fails.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Dispose_OfAConnection_EndsItOnlyAndLeavesTheDevice()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		IDeviceTransport other = Open(device);
		_ = await SayAsync(channel, "set a");
		bool aliveBefore = channel.IsAlive;

		// Act
		await channel.DisposeAsync();

		// Assert
		Assert.True(aliveBefore);
		Assert.False(channel.IsAlive);
		Assert.True(other.IsAlive);
		Assert.Equal(["set a"], device.Candidate);
		await Assert.ThrowsAsync<ObjectDisposedException>(async () => await channel.WriteAsync("set b\n", Ct));
	}

	/// <summary>
	/// Verifies that writing to a channel that the device closed fails with an input and output exception, and that data that was readable before the close stays readable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Write_AfterTheDeviceClosedTheChannel_FailsAndEarlierDataStaysReadable()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");
		device.Fault = InMemoryDeviceFault.DropBeforeCommit;
		await channel.WriteAsync("commit\n", Ct);

		// Act
		IOException failure = await Assert.ThrowsAsync<IOException>(async () => await channel.WriteAsync("set b\n", Ct));
		string leftOver = channel.ReadAvailable();

		// Assert
		Assert.Equal("The fake device closed the channel.", failure.Message);
		Assert.Equal("commit\r\n", leftOver);
		Assert.Equal(["set a"], device.Candidate);
	}

	/// <summary>
	/// Verifies that a write that is given a token that is already canceled sends nothing, and that a write of nothing is refused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Write_WithACanceledTokenOrNoData_SendsNothing()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await channel.WriteAsync("set a\n", canceled.Token));
		ArgumentNullException failure = await Assert.ThrowsAsync<ArgumentNullException>(async () => await channel.WriteAsync(null!, Ct));

		// Assert
		Assert.Equal("data", failure.ParamName);
		Assert.Empty(device.Candidate);
		Assert.Equal(string.Empty, channel.ReadAvailable());
	}

	/// <summary>
	/// Verifies that reading drains the channel: what was read is not read again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ReadAvailable_Drains_WhatWasReadIsNotReadAgain()
	{
		// Arrange
		(_, IDeviceTransport channel) = Connect();
		await channel.WriteAsync("one\n", Ct);
		await channel.WriteAsync("two\n", Ct);

		// Act
		string first = channel.ReadAvailable();
		string second = channel.ReadAvailable();

		// Assert
		Assert.Equal("one\r\nlab1>two\r\nlab1>", first);
		Assert.Equal(string.Empty, second);
	}

	/// <summary>
	/// Verifies that waiting for data that is already readable answers at once, without moving the clock.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForData_WithDataReadable_AnswersAtOnceAndLeavesTheClock()
	{
		// Arrange
		(_, IDeviceTransport channel) = Connect();
		await channel.WriteAsync("one\n", Ct);

		// Act
		bool readable = await channel.WaitForDataAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.True(readable);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that waiting for data that never comes moves the clock by exactly the timeout and answers that nothing is readable, and that a negative timeout, which means no limit, moves it by an hour.
	/// </summary>
	/// <param name="timeoutSeconds">The timeout in seconds, or a negative number for no limit.</param>
	/// <param name="advancedSeconds">The seconds that the clock is expected to have advanced.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(10, 10)]
	[InlineData(0, 0)]
	[InlineData(-1, 3600)]
	public async Task WaitForData_WithNothingReadable_AdvancesTheClockByTheTimeout(int timeoutSeconds, int advancedSeconds)
	{
		// Arrange
		(_, IDeviceTransport channel) = Connect();
		TimeSpan timeout = timeoutSeconds < 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(timeoutSeconds);

		// Act
		bool readable = await channel.WaitForDataAsync(timeout, Ct);

		// Assert
		Assert.False(readable);
		Assert.Equal(TimeSpan.FromSeconds(advancedSeconds), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that waiting on a channel that is closed and has nothing to read answers that nothing will come, without moving the clock, and that a canceled token ends a wait before it starts.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForData_OnAClosedChannelWithNothingToRead_AnswersFalseWithoutMovingTheClock()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		device.Fault = InMemoryDeviceFault.DropBeforeCommit;
		_ = await SayAsync(channel, "commit");
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		// Act
		bool readable = await channel.WaitForDataAsync(TimeSpan.FromMinutes(5), Ct);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await channel.WaitForDataAsync(TimeSpan.FromMinutes(5), canceled.Token));

		// Assert
		Assert.False(readable);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that the fuse of a connection allows six hours of the clock, counted from the creation of the connection and not from the start of the clock, and trips on the first moment past it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForData_PastSixHoursOfTheClockSinceTheConnectionWasMade_TripsTheFuse()
	{
		// Arrange
		_time.Advance(TimeSpan.FromHours(2));
		(_, IDeviceTransport channel) = Connect();

		// Act
		bool withinTheFuse = await channel.WaitForDataAsync(TimeSpan.FromHours(6), Ct);
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(async () => await channel.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct));

		// Assert
		Assert.False(withinTheFuse);
		Assert.Equal("Fake time ran past the fuse limit: a wait loop in the code under test is not terminating.", failure.Message);
		Assert.Equal(TimeSpan.FromHours(8) + TimeSpan.FromSeconds(1), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a channel that the device closed still answers that data is readable while some is left, without moving the clock, and answers that nothing will come once it has been read.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForData_OnAClosedChannelWithUnreadData_AnswersTrueUntilItIsRead()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		device.Fault = InMemoryDeviceFault.DropBeforeCommit;
		await channel.WriteAsync("commit\n", Ct);

		// Act
		bool beforeTheRead = await channel.WaitForDataAsync(TimeSpan.FromMinutes(5), Ct);
		string read = channel.ReadAvailable();
		bool afterTheRead = await channel.WaitForDataAsync(TimeSpan.FromMinutes(5), Ct);

		// Assert
		Assert.True(beforeTheRead);
		Assert.Equal("commit\r\n", read);
		Assert.False(afterTheRead);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	#endregion

	#region Construction

	/// <summary>
	/// Verifies that a device refuses a name that cannot start a prompt, and that connecting refuses a missing clock.
	/// </summary>
	/// <param name="name">The name that is refused.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	public void New_WithoutAName_Throws(string? name)
	{
		// Arrange
		Func<InMemoryDevice> create = () => new InMemoryDevice(name!);

		// Act
		ArgumentException failure = Assert.ThrowsAny<ArgumentException>(create);

		// Assert
		Assert.Equal("name", failure.ParamName);
	}

	/// <summary>
	/// Verifies that connecting without a clock is refused with an argument exception that names the parameter.
	/// </summary>
	[Fact]
	public void Attach_WithoutAClock_Throws()
	{
		// Arrange
		InMemoryDevice device = new("lab1");

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => device.Attach(null!));

		// Assert
		Assert.Equal("time", failure.ParamName);
	}

	/// <summary>
	/// Verifies that the directory of the devices hands out one device for each host, ignoring case, named by the first spelling of the host.
	/// </summary>
	[Fact]
	public void For_OnTheDirectory_ReturnsOneDeviceForEachHostIgnoringCase()
	{
		// Arrange
		InMemoryDevices devices = new();

		// Act
		InMemoryDevice first = devices.For("Lab1.example.test");
		InMemoryDevice again = devices.For("lab1.EXAMPLE.test");
		InMemoryDevice other = devices.For("lab2.example.test");

		// Assert
		Assert.Same(first, again);
		Assert.NotSame(first, other);
		Assert.Equal("Lab1.example.test", first.Name);
	}

	/// <summary>
	/// Verifies that the directory refuses a host that is missing or blank.
	/// </summary>
	/// <param name="host">The host that is refused.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ")]
	public void For_WithoutAHost_Throws(string? host)
	{
		// Arrange
		InMemoryDevices devices = new();

		// Act
		ArgumentException failure = Assert.ThrowsAny<ArgumentException>(() => devices.For(host!));

		// Assert
		Assert.Equal("host", failure.ParamName);
	}

	#endregion
}
