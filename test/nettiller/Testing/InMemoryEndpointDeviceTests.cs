// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental endpoint double

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of <see cref="InMemoryEndpointDevice"/>: scripted replies, faults and delays, and what the device counted.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryEndpointDeviceTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the first rule that matches answers, that a fault is thrown after the request was counted and that an unscripted request fails without being quoted.
	/// </summary>
	[Fact]
	public async Task SendAsync_AnswersByTheFirstMatchingRule()
	{
		// Arrange
		InMemoryEndpointDevice device = new InMemoryEndpointDevice()
			.Reply(static request => request.StartsWith("get", StringComparison.Ordinal), "first")
			.Reply(static _ => false, "never")
			.Fail(static request => request == "break", new IOException("broken-fake"))
			.Reply(static request => request == "get /a", "second");
		await using InMemoryEndpointConnection connection = device.Connect();

		// Act and Assert
		Assert.Equal("first", await connection.SendAsync("get /a", Ct));
		_ = await Assert.ThrowsAsync<IOException>(async () => await connection.SendAsync("break", Ct));
		InvalidOperationException unknown = await Assert.ThrowsAsync<InvalidOperationException>(async () => await connection.SendAsync("secret-fake", Ct));
		Assert.DoesNotContain("secret-fake", unknown.Message, StringComparison.Ordinal);
		Assert.Equal(3, device.RequestsSeen);
		Assert.Equal(1, device.ConnectionsOpened);
	}

	/// <summary>
	/// Verifies that a delayed reply arrives when the clock of the device passes the delay, and that a closed connection sends nothing.
	/// </summary>
	[Fact]
	public async Task SendAsync_WaitsOnTheClock_AndRefusesAfterDisposal()
	{
		// Arrange
		ManualTimeProvider time = new();
		InMemoryEndpointDevice device = new InMemoryEndpointDevice(time).Reply(static _ => true, "late", TimeSpan.FromSeconds(10));
		InMemoryEndpointConnection connection = device.Connect();

		// Act
		Task<string> pending = connection.SendAsync("get", Ct).AsTask();
		bool early = pending.IsCompleted;
		time.Advance(TimeSpan.FromSeconds(10));

		// Assert
		Assert.False(early);
		Assert.Equal("late", await pending);
		await connection.DisposeAsync();
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await connection.SendAsync("get", Ct));
		Assert.Equal(1, device.RequestsSeen);
	}
}
