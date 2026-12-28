// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// Which network process the monitor attaches a session it keeps to: one that logged in as the session was started, with
/// the current secret. The monitor judges this from its own record of the logins.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ResumeAttachTests : IAsyncLifetime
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

	[Theory]
	[Trait("Case", "TC-RESUME-043")]
	[InlineData("bob", false)]
	[InlineData(ClientPeer.USER, true)]
	public async Task Attach_WithAnotherLogin_IsRefusedAndTheSessionStays(string user, bool withKey)
	{
		byte[] secret = await HoldAsync();
		ResumeMonitor.Link other = await _monitor.LoginAsync(user, withKey);

		SshMonitorRefused refused = Assert.IsType<SshMonitorRefused>(await other.AttachAsync(secret));

		// The same answer as for a secret that does not exist.
		Assert.Equal(SshMonitorRefusal.Denied, refused.Reason);
		Assert.Single(_monitor.Detached.Held());
	}

	[Fact]
	[Trait("Case", "TC-RESUME-044")]
	public async Task Attach_WithASecretThatServedOnce_IsRefused()
	{
		byte[] secret = await HoldAsync();
		ResumeMonitor.Link first = await _monitor.LoginAsync();
		_ = Assert.IsType<SshMonitorAttached>(await first.AttachAsync(secret));

		ResumeMonitor.Link second = await _monitor.LoginAsync();
		SshMonitorRefused refused = Assert.IsType<SshMonitorRefused>(await second.AttachAsync(secret));

		Assert.Equal(SshMonitorRefusal.Denied, refused.Reason);
		Assert.Equal(0, first.Killed);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-045")]
	public async Task Attach_WhileTheOldProcessServes_EndsThatProcess()
	{
		ResumeMonitor.Link old = await _monitor.LoginAsync();
		(uint _, byte[] secret) = await old.StartAsync();
		ResumeMonitor.Link next = await _monitor.LoginAsync();

		_ = Assert.IsType<SshMonitorAttached>(await next.AttachAsync(secret));
		await old.Serving.WaitAsync(_timeout.Token);

		Assert.Equal(1, old.Killed);
		Assert.False(_monitor.Commands.Started.Single().Disposed.IsCompleted);
	}

	// A session whose transport was lost, and its secret.
	private async Task<byte[]> HoldAsync()
	{
		ResumeMonitor.Link link = await _monitor.LoginAsync();
		(uint _, byte[] secret) = await link.StartAsync();
		await link.SendAsync(new SshMonitorTransportLost());
		_ = Assert.IsType<SshMonitorDone>(await link.ReadAsync());
		await link.StopAsync();
		await _monitor.UntilHeldAsync(1);

		return secret;
	}
}
