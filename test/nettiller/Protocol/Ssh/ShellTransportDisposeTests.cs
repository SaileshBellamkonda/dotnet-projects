// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The dispose of the SSH shell transport when a second caller arrives while the first one is still starting the teardown of the connection.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class ShellTransportDisposeTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task SecondDispose_WhileTheFirstIsStartingTheTeardown_WaitsForTheCloseToFinish()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		HookedTimeProvider time = new();
		SshShellTransport transport = (SshShellTransport)await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(Request(server, time), Ct);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), Ct);
		Task? second = null;
		bool secondCompletedAtOnce = false;
		int hookCalls = 0;
		int disposingThread = Environment.CurrentManagedThreadId;
		time.OnCreateTimer = () =>
		{
			// The first dispose starts the teardown and then waits for it on this clock, so the timer of that wait is created inside the first dispose, on its thread: a second caller arrives at
			// that moment. The result is only captured here, and asserted after the dispose.
			if (Environment.CurrentManagedThreadId == disposingThread && Interlocked.CompareExchange(ref hookCalls, 1, 0) == 0)
			{
				second = transport.DisposeAsync().AsTask();
				secondCompletedAtOnce = second.IsCompleted;
			}
		};

		// Act
		await transport.DisposeAsync();
		Assert.NotNull(second);
		await second.WaitAsync(TimeSpan.FromSeconds(15), Ct);

		// Assert
		Assert.Equal(1, hookCalls);
		Assert.False(secondCompletedAtOnce);
		Assert.True(transport.Connection.CloseTask is { IsCompleted: true }, "The dispose returned before the teardown had finished.");
		Assert.True(await server.WaitForNoSessionsAsync(TimeSpan.FromSeconds(15), Ct));
	}

	private static DeviceTransportRequest Request(CarrierServer server, TimeProvider timeProvider) =>
		new()
		{
			Host = CarrierServer.HOST,
			Port = server.Port,
			DeviceType = "linux",
			Username = CarrierServerOptions.DEFAULT_USER,
			Password = CarrierServerOptions.DEFAULT_PASSWORD,
			ConnectionTimeout = TimeSpan.FromSeconds(20),
			SessionCloseTimeout = TimeSpan.FromSeconds(10),
			TimeProvider = timeProvider,
		};

	/// <summary>A clock that is the system clock and tells the test when a timer is created.</summary>
	private sealed class HookedTimeProvider : TimeProvider
	{
		/// <summary>Gets or sets the action that runs whenever a timer is created.</summary>
		/// <value>The action, or <see langword="null"/> for none.</value>
		internal Action? OnCreateTimer { get; set; }

		/// <inheritdoc/>
		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			OnCreateTimer?.Invoke();
			return base.CreateTimer(callback, state, dueTime, period);
		}
	}
}
