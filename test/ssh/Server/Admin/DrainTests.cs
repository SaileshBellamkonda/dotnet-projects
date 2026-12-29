// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Admin.Doubles;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Admin;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DrainTests : AdminTestBase
{
	private readonly ManualTimeProvider _time = new();

	[Fact]
	[Trait("Case", "TC-ADMIN-018")]
	public async Task Drain_StopsListeningAndDisconnectsWhatIsLeftAfterTheDrainTime()
	{
		await using AdminHost host = await StartAsync();
		Session alice = await host.OpenShellAsync("alice", Token);
		Session bob = await host.OpenShellAsync("bob", Token);

		Task drain = host.Administration.DrainAsync(Ops, Token).AsTask();
		await host.Listener.Disposed.WaitAsync(Token);
		await SettleAsync();
		_time.Advance(TimeSpan.FromSeconds(10));
		alice.Program.End();
		await alice.Connection.DisposeAsync();
		_time.Advance(TimeSpan.FromSeconds(20) - TimeSpan.FromMilliseconds(1));
		await SettleAsync();

		Assert.False(drain.IsCompleted);
		Assert.False(bob.Connection.Closed.IsCompleted);

		_time.Advance(TimeSpan.FromMilliseconds(1));

		Assert.Equal(SshDisconnectReason.ByApplication, await DisconnectReasonAsync(bob.Connection));
		await drain.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-019")]
	public async Task DrainWithoutSessions_CompletesAtOnce()
	{
		await using AdminHost host = await StartAsync();

		await host.Administration.DrainAsync(Ops, Token).AsTask().WaitAsync(Token);

		Assert.True(host.Listener.Disposed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-020")]
	public async Task Handshake_IsDisconnectedWithoutWaiting()
	{
		await using AdminHost host = await StartAsync();
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		FixedPassword password = AdminHost.PasswordAfter(gate.Task);
		Task<ISshConnection> connecting = host.ConnectAsync("alice", Token, password: password).AsTask();
		await password.Asked.WaitAsync(Token);

		await host.Administration.DrainAsync(Ops, Token).AsTask().WaitAsync(Token);
		gate.SetResult();

		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(() => connecting);
		Assert.Equal(SshDisconnectReason.ByApplication, ended.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-021")]
	public async Task NewSessionDuringADrain_IsRefused()
	{
		await using AdminHost host = await StartAsync();
		Session alice = await host.OpenShellAsync("alice", Token);

		Task drain = host.Administration.DrainAsync(Ops, Token).AsTask();
		await host.Listener.Disposed.WaitAsync(Token);
		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await alice.Connection.OpenChannelAsync("session", cancellationToken: Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		alice.Program.End();
		await alice.Connection.DisposeAsync();
		await drain.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-022")]
	public async Task ActionsAtTheSameTime_AllReturnAndTheDrainLeavesNothing()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token, new AdminSettings { Options = static options => options.DrainTimeout = TimeSpan.FromSeconds(1) });
		Task[] clients = [.. Enumerable.Range(0, 20).Select(_ => Task.Run(() => OpenAndCloseAsync(host), Token))];
		ISshServerAdministration administration = host.Administration;

		Task listing = administration.ListSessionsAsync(Ops, Token).AsTask();
		Task terminating = Task.Run(
			async () =>
			{
				foreach (SshServerConnectionInfo session in await administration.ListSessionsAsync(Ops, Token))
				{
					await administration.TerminateAsync(Ops, session.ConnectionId, cancellationToken: Token);
				}
			},
			Token);
		// The drain may come first, which refuses the reload.
		Task reloading = Task.Run(
			async () =>
			{
				try
				{
					await administration.ReloadAsync(Ops, Token);
				}
				catch (SshServerReloadException refused) when (refused.Message.Contains("drains or stops", StringComparison.Ordinal))
				{
				}
			},
			Token);
		Task draining = administration.DrainAsync(Ops, Token).AsTask();

		await Task.WhenAll(listing, terminating, reloading, draining).WaitAsync(Token);
		await Task.WhenAll(clients).WaitAsync(Token);

		Assert.Empty(await administration.ListSessionsAsync(Ops, Token));
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-027")]
	public async Task DrainTimeThatNoTimerTakes_FailsTheStart()
	{
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(
			async () => await AdminHost.StartAsync(Token, new AdminSettings { Options = static options => options.DrainTimeout = TimeSpan.FromDays(50) }));

		Assert.Contains("drain time", failure.Message, StringComparison.Ordinal);
	}

	private Task<AdminHost> StartAsync() => AdminHost.StartAsync(Token, new AdminSettings { TimeProvider = _time });

	/// <summary>Gives the server time to register its timers before the clock moves.</summary>
	private Task SettleAsync() => Task.Delay(100, Token);

	private async Task OpenAndCloseAsync(AdminHost host)
	{
		try
		{
			await using ISshConnection connection = await host.ConnectAsync("alice", Token);
			await AdminHost.ExecAsync(connection, Token);
		}
		catch (Exception failure) when (failure is SshException or IOException)
		{
			// The drain and the terminations end some of these connections, and later ones are refused.
		}
	}
}
