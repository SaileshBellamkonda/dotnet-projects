// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="DeviceSession.ConfigLinesSent"/> when a second configuration send is refused because one is already running: the refused call touches nothing, so the count of the running send
/// stays what it was. A call that is refused before it writes, on its own merits, still reports zero.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionConfigLineCountTests
{
	private static readonly ConfigOptions _noModeChange = new() { EnterConfigMode = false, ExitConfigMode = false, VerifyCommandEcho = false };

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private Task<DeviceSession> OpenAsync(GatedTransport transport)
	{
		PlatformDescriptor descriptor = VendorDescriptors.CiscoIos();
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = descriptor.Name,
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
			DriverRegistry = DescriptorDriver.RegistryOf(descriptor),
			SessionCloseTimeout = TimeSpan.FromSeconds(10),
		};
		return DeviceSession.CreateAsync(transport, options, Ct);
	}

	/// <summary>
	/// Verifies that a second configuration send that is refused while the first one runs leaves the count of the first one alone.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenRefusedWhileAnotherSendRuns_KeepsTheCountOfTheRunningSend()
	{
		// Arrange
		await using GatedTransport transport = new(_time, "router>");
		DeviceSession session = await OpenAsync(transport);
		transport.Block();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<ConfigResult> running = session.SendConfigAsync(["hostname a", "hostname b"], _noModeChange, cancellation.Token);
		int countOfTheRunningSend = session.ConfigLinesSent;

		// Act
		InvalidOperationException refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => session.SendConfigAsync(["hostname c"], _noModeChange, Ct));
		int countAfterTheRefusal = session.ConfigLinesSent;
		await cancellation.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct));
		await session.DisposeAsync();

		// Assert
		Assert.Contains("one operation at a time", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(1, countOfTheRunningSend);
		Assert.Equal(countOfTheRunningSend, countAfterTheRefusal);
		Assert.DoesNotContain("hostname c\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a send whose request the preflight refuses still reports zero after an earlier send counted lines, and that the refusal is the failure the caller sees.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheRequestIsRefusedBeforeItWrites_ReportsZero()
	{
		// Arrange
		await using GatedTransport transport = new(_time, "router>");
		await using DeviceSession session = await OpenAsync(transport);
		_ = await session.SendConfigAsync(["hostname a", "hostname b"], _noModeChange, Ct);
		int writes = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => session.SendConfigAsync(["hostname\nc"], _noModeChange, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.Equal(writes, transport.Writes.Count);
		Assert.True(session.IsShellStateKnown);
	}
}
