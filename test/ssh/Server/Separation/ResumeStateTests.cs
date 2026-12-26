// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// What a session the monitor keeps does when its network process ends: a transport that the process says is lost holds
/// it, and every other end of the process ends it.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ResumeStateTests : IAsyncLifetime
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private ResumeMonitor _monitor = null!;

	public ValueTask InitializeAsync()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(30));
		_monitor = new ResumeMonitor(_timeout.Token);

		return ValueTask.CompletedTask;
	}

	public async ValueTask DisposeAsync()
	{
		await _monitor.DisposeAsync();
		_timeout.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-RESUME-041")]
	public async Task LostTransport_HoldsTheSessionAndItsProgram()
	{
		ResumeMonitor.Link link = await _monitor.LoginAsync();
		_ = await link.StartAsync();

		await link.SendAsync(new SshMonitorTransportLost());
		_ = Assert.IsType<SshMonitorDone>(await link.ReadAsync());
		await link.StopAsync();

		// Held, and the program is left to run.
		await _monitor.UntilHeldAsync(1);
		Assert.False(_monitor.Commands.Started.Single().Disposed.IsCompleted);
	}

	[Theory]
	[Trait("Case", "TC-RESUME-042")]
	[InlineData("crashed")]
	[InlineData("disconnected")]
	[InlineData("violation")]
	[InlineData("violation after a loss")]
	public async Task AnyOtherEndOfTheProcess_EndsTheSession(string end)
	{
		ResumeMonitor.Link link = await _monitor.LoginAsync();
		_ = await link.StartAsync();

		if (end == "violation after a loss")
		{
			await link.SendAsync(new SshMonitorTransportLost());
			_ = Assert.IsType<SshMonitorDone>(await link.ReadAsync());
		}

		if (end == "disconnected")
		{
			await link.SendAsync(new SshMonitorDisconnect { Reason = (uint)SshDisconnectReason.ByApplication });
		}
		else if (end != "crashed")
		{
			// Data for a stream that was never issued.
			await link.SendAsync(new SshMonitorData { StreamId = 99, Data = [1] });
		}

		if (end != "crashed")
		{
			await link.Serving.WaitAsync(_timeout.Token);
		}

		await link.StopAsync();
		await _monitor.Commands.Started.Single().Disposed.WaitAsync(_timeout.Token);

		Assert.Empty(_monitor.Detached.Held());
	}
}
