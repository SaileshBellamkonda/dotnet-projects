// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

public sealed partial class NetTillerClientTests
{
	#region Concurrency gate

	/// <summary>
	/// Verifies that a second operation on the same device waits for the first to finish and then runs.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OnABusyDevice_WaitsForTheRunningOperation()
	{
		// Arrange
		Harness h = CreateHarness();
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> first = h.Client.ExecuteAsync(
			_linuxTarget,
			async (_, _) =>
			{
				started.SetResult();
				await release.Task;
				return 1;
			},
			Ct);
		await started.Task;

		// Act
		Task<CommandResult> second = h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct);
		await Task.Yield();
		bool connectedWhileBusy = h.Farm.Factory.Connections.Count > 1;
		release.SetResult();
		await first;
		await second;

		// Assert
		Assert.False(connectedWhileBusy);
		Assert.Equal(2, h.Farm.Factory.Connections.Count);
	}

	/// <summary>
	/// Verifies that the acquire timeout, measured by the time provider, turns into a busy error and the failed attempt is counted.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheDeviceStaysBusy_ThrowsDeviceBusyExceptionAfterTheAcquireTimeout()
	{
		// Arrange
		Harness h = CreateHarness(o => o.SessionAcquireTimeout = TimeSpan.FromSeconds(3));
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> first = h.Client.ExecuteAsync(
			_linuxTarget,
			async (_, _) =>
			{
				started.SetResult();
				await release.Task;
				return 1;
			},
			Ct);
		await started.Task;
		Task<CommandResult> second = h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct);
		await Task.Yield();

		// Act
		_time.Advance(TimeSpan.FromSeconds(3));

		// Assert
		await Assert.ThrowsAsync<DeviceBusyException>(() => second);
		release.SetResult();
		await first;
		Assert.Equal("busy", Assert.Single(h.Recorder.Of("nettiller.session.connect.failures")).Tags["outcome"]);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that the gate is per device: an operation on another host is not blocked.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OnAnotherDevice_IsNotBlocked()
	{
		// Arrange
		Harness h = CreateHarness();
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> first = h.Client.ExecuteAsync(
			_linuxTarget,
			async (_, _) =>
			{
				started.SetResult();
				await release.Task;
				return 1;
			},
			Ct);
		await started.Task;

		// Act
		CommandResult other = await h.Client.SendCommandAsync(new DeviceTarget("other.example.com"), "uname -r", cancellationToken: Ct);
		release.SetResult();
		await first;

		// Assert
		Assert.NotNull(other);
	}

	/// <summary>
	/// Verifies that a failed connection releases the gate so the next attempt is not blocked.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenConnectingFails_ReleasesTheGate()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.Factory.FailNextConnect(new DeviceConnectionException("refused"));

		// Act
		await Assert.ThrowsAsync<DeviceConnectionException>(() => h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct));
		CommandResult result = await h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.NotNull(result);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	#endregion
}
