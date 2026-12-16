// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class DeviceSessionReadTests
{
	#region ReadChannelTimingAsync

	/// <summary>
	/// Verifies that a timing read waits for a quiet period after the last data.
	/// </summary>
	[Fact]
	public async Task ReadChannelTimingAsync_ReturnsAfterTheQuietPeriod()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("out1\r\n");
		transport.EmitAfter(TimeSpan.FromMilliseconds(300), "out2\r\n");
		TimeSpan before = _time.Elapsed;

		// Act
		string data = await session.ReadChannelTimingAsync(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal("out1\nout2\n", data);
		Assert.True(_time.Elapsed - before >= TimeSpan.FromSeconds(2));
	}

	/// <summary>
	/// Verifies that data arriving during the last-read pause extends the read.
	/// </summary>
	[Fact]
	public async Task ReadChannelTimingAsync_WithDataDuringTheLastReadPause_KeepsReading()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("part1;");
		transport.EmitAfter(TimeSpan.FromSeconds(1), "part2;");
		transport.EmitAfter(TimeSpan.FromSeconds(3), "part3;");

		// Act
		string data = await session.ReadChannelTimingAsync(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal("part1;part2;part3;", data);
	}

	/// <summary>
	/// Verifies that a silent device makes a timing read fail at the absolute limit.
	/// </summary>
	[Fact]
	public async Task ReadChannelTimingAsync_WithNoData_ThrowsTimeout()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.ReadChannelTimingAsync(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), Ct));

		// Assert
		Assert.Equal(string.Empty, exception.PartialOutput);
	}

	/// <summary>
	/// Verifies that a device that never goes quiet hits the absolute limit and reports what was read.
	/// </summary>
	[Fact]
	public async Task ReadChannelTimingAsync_WithContinuousOutput_ThrowsTimeoutWithPartialOutput()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		for (int second = 0; second < 20; second++)
		{
			transport.EmitAfter(TimeSpan.FromSeconds(second), $"[{second}]");
		}

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.ReadChannelTimingAsync(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(6), Ct));

		// Assert
		Assert.NotNull(exception.PartialOutput);
		Assert.StartsWith("[0][1][2]", exception.PartialOutput, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a zero timeout removes the absolute limit.
	/// </summary>
	[Fact]
	public async Task ReadChannelTimingAsync_WithZeroTimeout_OnlyEndsWhenTheDeviceGoesQuiet()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		for (int second = 0; second < 300; second++)
		{
			transport.EmitAfter(TimeSpan.FromSeconds(second), "x");
		}

		// Act
		string data = await session.ReadChannelTimingAsync(TimeSpan.FromSeconds(2), TimeSpan.Zero, Ct);

		// Assert
		Assert.Equal(new string('x', 300), data);
	}

	#endregion
}
