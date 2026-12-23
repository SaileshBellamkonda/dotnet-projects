// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.NetworkInformation;
using System.Net.Sockets;

using GoldBull.Ssh.Server.Admin.Doubles;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Admin;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionAdministrationTests : AdminTestBase
{
	[Fact]
	[Trait("Case", "TC-ADMIN-001")]
	public async Task List_GivesEverySessionAndIsAudited()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		Session alice = await host.OpenShellAsync("alice", Token);
		Session bob = await host.OpenShellAsync("bob", Token);

		IReadOnlyList<SshServerConnectionInfo> sessions = await host.Administration.ListSessionsAsync(Ops, Token);

		Assert.Equal(["alice", "bob"], sessions.Select(static session => session.User?.UserName).Order(StringComparer.Ordinal));
		Assert.Equal(new[] { alice.Id, bob.Id }.Order(StringComparer.Ordinal), sessions.Select(static session => session.ConnectionId).Order(StringComparer.Ordinal));
		Assert.All(sessions, static session =>
		{
			Assert.Equal(new IPEndPoint(IPAddress.Parse("192.0.2.7"), 50000), session.RemoteEndPoint);
			Assert.NotEqual(default, session.Started);
			Assert.Equal(["session"], session.Channels);
		});
		SshAuditEvent listed = Assert.Single(await host.Audit.WaitForAsync(1, Token));
		Assert.Equal(SshAdministrationAuditActions.LIST, listed.Action);
		Assert.Equal("ops", listed.UserName);
		Assert.Equal(SshAuditOutcome.Success, listed.Outcome);
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-002")]
	public async Task RefusedPrincipal_ChangesNothingAndEveryRefusalIsAudited()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		Session alice = await host.OpenShellAsync("alice", Token);
		SshAdminPrincipal mallory = new("mallory");
		ISshServerAdministration administration = host.Administration;

		(SshAdministrationAction Action, Func<Task> Call)[] calls =
		[
			(SshAdministrationAction.List, async () => await administration.ListSessionsAsync(mallory, Token)),
			(SshAdministrationAction.Watch, async () => await administration.WatchAsync(mallory, alice.Id, Token)),
			(SshAdministrationAction.Terminate, async () => await administration.TerminateAsync(mallory, alice.Id, cancellationToken: Token)),
			(SshAdministrationAction.Reload, async () => await administration.ReloadAsync(mallory, Token)),
			(SshAdministrationAction.Drain, async () => await administration.DrainAsync(mallory, Token)),
		];

		foreach ((SshAdministrationAction action, Func<Task> call) in calls)
		{
			SshAdministrationDeniedException denied = await Assert.ThrowsAsync<SshAdministrationDeniedException>(call);
			Assert.Equal(action, denied.Action);
			Assert.Equal(mallory, denied.Principal);
		}

		Assert.Equal(alice.Id, Assert.Single(host.Connections.List()).ConnectionId);
		Assert.False(host.Listener.Disposed.IsCompleted);
		Assert.False(alice.Program.Disposed.IsCompleted);
		IReadOnlyList<SshAuditEvent> events = await host.Audit.WaitForAsync(calls.Length, Token);
		Assert.Equal(calls.Length, events.Count);
		Assert.All(events, static item =>
		{
			Assert.Equal("mallory", item.UserName);
			Assert.Equal(SshAuditOutcome.Denied, item.Outcome);
		});
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-003")]
	public async Task WithoutAnAuthorizer_EverythingIsRefused()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token, new AdminSettings { Authorizer = false });
		Session alice = await host.OpenShellAsync("alice", Token);

		await Assert.ThrowsAsync<SshAdministrationDeniedException>(async () => await host.Administration.ListSessionsAsync(Ops, Token));
		await Assert.ThrowsAsync<SshAdministrationDeniedException>(async () => await host.Administration.WatchAsync(Ops, alice.Id, Token));
		await Assert.ThrowsAsync<SshAdministrationDeniedException>(async () => await host.Administration.TerminateAsync(Ops, alice.Id, cancellationToken: Token));
		await Assert.ThrowsAsync<SshAdministrationDeniedException>(async () => await host.Administration.ReloadAsync(Ops, Token));
		await Assert.ThrowsAsync<SshAdministrationDeniedException>(async () => await host.Administration.DrainAsync(Ops, Token));

		Assert.Single(host.Connections.List());
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-004")]
	public async Task DefaultSettings_OpenNoNetworkEndpoint()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The sockets of one process are read from /proc.");
		int before = ListeningSockets();

		using (TcpListener control = new(IPAddress.Loopback, 0))
		{
			control.Start();
			Assert.Equal(before + 1, ListeningSockets());
		}

		await using AdminHost host = await AdminHost.StartAsync(Token);
		await host.Administration.ListSessionsAsync(Ops, Token);

		Assert.Equal(before, ListeningSockets());
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-005")]
	public async Task TransportWithoutAPrincipal_StopsTheStart()
	{
		Transport trusted = new("authenticated-transport", suppliesPrincipal: true);
		await using AdminHost working = await AdminHost.StartAsync(Token, new AdminSettings { Transport = trusted });
		Transport open = new("open-transport", suppliesPrincipal: false);
		await using AdminHost refused = AdminHost.Create(new AdminSettings { Transport = open });

		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(() => refused.StartServicesAsync(Token));

		Assert.Contains("open-transport", failure.Message, StringComparison.Ordinal);
		Assert.False(open.Started);
		Assert.True(trusted.Started);
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-006")]
	public async Task Watch_ReceivesTheOutputAndItsStartAndEndAreAudited()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		Session alice = await host.OpenShellAsync("alice", Token);

		await using (ISshSessionWatch watch = await WatchAsync(host, alice))
		{
			await alice.Program.WriteAsync("output of the command\n", Token);

			Assert.Equal(alice.Id, watch.ConnectionId);
			await ReadUntilAsync(watch.Output, "output of the command");
		}

		IReadOnlyList<SshAuditEvent> events = await host.Audit.WaitForAsync(2, Token);
		Assert.Equal([SshAdministrationAuditActions.WATCH, SshAdministrationAuditActions.WATCH_END], events.Select(static item => item.Action));
		Assert.All(events, item =>
		{
			Assert.Equal("ops", item.UserName);
			Assert.Equal(alice.Id, item.Target);
		});
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-007")]
	public async Task WatchThePolicyRefuses_DeliversNothingAndIsAudited()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		Session alice = await host.OpenShellAsync("alice", Token);
		Session bob = await host.OpenShellAsync("bob", Token);

		await Assert.ThrowsAsync<SshAdministrationDeniedException>(async () => await host.Administration.WatchAsync(Ops, bob.Id, Token));
		await using ISshSessionWatch allowed = await WatchAsync(host, alice);

		IReadOnlyList<SshAuditEvent> events = await host.Audit.WaitForAsync(2, Token);
		Assert.Equal(SshAuditOutcome.Denied, events[0].Outcome);
		Assert.Equal(bob.Id, events[0].Target);
		Assert.Equal(SshAuditOutcome.Success, events[1].Outcome);
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-008")]
	public async Task User_IsToldOnlyWhenThePolicySaysSo()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token, new AdminSettings { Options = static options => options.WatchNotice = "watch-notice" });
		Session alice = await host.OpenShellAsync("alice", Token);
		Stream errors = alice.Channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);

		await using (ISshSessionWatch told = await WatchAsync(host, alice))
		{
			await ReadUntilAsync(errors, "watch-notice");
		}

		host.Watching.TellUser = false;
		await using ISshSessionWatch silent = await WatchAsync(host, alice);
		await alice.Program.WriteAsync("after-the-watch\n", Token);
		await ReadUntilAsync(alice.Channel.Stream, "after-the-watch");
		alice.Program.End();

		using MemoryStream rest = new();
		await errors.CopyToAsync(rest, Token);
		Assert.DoesNotContain("watch-notice", Encoding.UTF8.GetString(rest.ToArray()), StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-009")]
	public async Task Watcher_CannotType()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		Session alice = await host.OpenShellAsync("alice", Token);
		await using ISshSessionWatch watch = await WatchAsync(host, alice);

		Assert.False(watch.Output.CanWrite);
		await Assert.ThrowsAsync<NotSupportedException>(async () => await watch.Output.WriteAsync("intruder\n"u8.ToArray(), Token));
		await alice.Channel.Stream.WriteAsync("owner\n"u8.ToArray(), Token);

		Assert.Equal("owner\n", await ReadUntilAsync(alice.Program.Stream, "\n"));
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-010")]
	public async Task Watcher_SeesNoInput()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		Session alice = await host.OpenShellAsync("alice", Token);
		await using ISshSessionWatch watch = await WatchAsync(host, alice);

		await alice.Channel.Stream.WriteAsync("s3cret\n"u8.ToArray(), Token);
		await ReadUntilAsync(alice.Program.Stream, "s3cret\n");
		await alice.Program.WriteAsync("accepted\n", Token);

		Assert.DoesNotContain("s3cret", await ReadUntilAsync(watch.Output, "accepted"), StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-011")]
	public async Task SlowWatcher_NeverDelaysTheSessionAndLostOutputIsMarked()
	{
		const int BLOCK = 64 * 1024;
		const int BLOCKS = 1024;
		await using AdminHost host = await AdminHost.StartAsync(Token);
		Session alice = await host.OpenShellAsync("alice", Token);
		await using ISshSessionWatch watch = await WatchAsync(host, alice);

		Task writing = Task.Run(
			async () =>
			{
				byte[] block = new byte[BLOCK];

				for (int index = 0; index < BLOCKS; index++)
				{
					await alice.Program.Stream.WriteAsync(block, Token);
				}

				alice.Program.End();
			},
			Token);
		await alice.Channel.Stream.CopyToAsync(Stream.Null, Token);
		await writing;
		await alice.Connection.DisposeAsync();
		using MemoryStream watched = new();
		await watch.Output.CopyToAsync(watched, Token);

		Assert.InRange(watched.Length, 1, 1024 * 1024);
		Assert.NotEmpty(watch.Gaps);
		Assert.Equal((long)BLOCK * BLOCKS, watched.Length + watch.Gaps.Sum(static gap => gap.Length));
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-012")]
	public async Task WatcherThatFails_DoesNotAffectTheSession()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		Session alice = await host.OpenShellAsync("alice", Token);

		await using (ISshSessionWatch watch = await WatchAsync(host, alice))
		{
			await alice.Program.WriteAsync("first\n", Token);
			using MemoryStream full = new(new byte[1]);
			await Assert.ThrowsAsync<NotSupportedException>(() => watch.Output.CopyToAsync(full, Token));
		}

		Assert.Equal(SshAdministrationAuditActions.WATCH_END, (await host.Audit.WaitForAsync(2, Token))[1].Action);
		await alice.Program.WriteAsync("second\n", Token);
		await ReadUntilAsync(alice.Channel.Stream, "second");
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-013")]
	public async Task Terminate_EndsThatSessionOnly()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		Session alice = await host.OpenShellAsync("alice", Token);
		Session bob = await host.OpenShellAsync("bob", Token);

		Assert.True(await host.Administration.TerminateAsync(Ops, alice.Id, "maintenance", Token));

		Assert.Equal(SshDisconnectReason.ByApplication, await DisconnectReasonAsync(alice.Connection));
		await alice.Program.Disposed.WaitAsync(Token);
		await bob.Program.WriteAsync("still-here\n", Token);
		await ReadUntilAsync(bob.Channel.Stream, "still-here");
		SshAuditEvent ended = Assert.Single(await host.Audit.WaitForAsync(1, Token));
		Assert.Equal(SshAdministrationAuditActions.TERMINATE, ended.Action);
		Assert.Equal("ops", ended.UserName);
		Assert.Equal(alice.Id, ended.Target);
		Assert.Equal(SshAuditOutcome.Success, ended.Outcome);
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-014")]
	public async Task TerminateOfAnEndedSession_SaysThereIsNone()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		Session alice = await host.OpenShellAsync("alice", Token);
		await alice.Connection.DisposeAsync();

		while (host.Connections.List().Count > 0)
		{
			await Task.Delay(10, Token);
		}

		Assert.False(await host.Administration.TerminateAsync(Ops, alice.Id, cancellationToken: Token));
	}

	// What leaves no trace is not carried out, so an administrator cannot act while the trail is down.
	[Fact]
	[Trait("Case", "TC-ADMIN-023")]
	public async Task ActionThatCannotBeAudited_IsNotCarriedOut()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		Session alice = await host.OpenShellAsync("alice", Token);
		host.Audit.Fail = true;

		await Assert.ThrowsAsync<SshAdministrationDeniedException>(async () => await host.Administration.ListSessionsAsync(Ops, Token));
		await Assert.ThrowsAsync<SshAdministrationDeniedException>(async () => await host.Administration.WatchAsync(Ops, alice.Id, Token));
		await Assert.ThrowsAsync<SshAdministrationDeniedException>(async () => await host.Administration.TerminateAsync(Ops, alice.Id, cancellationToken: Token));

		Assert.Equal(alice.Id, Assert.Single(host.Connections.List()).ConnectionId);
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-024")]
	public async Task WatchesAboveTheLimit_AreRefusedUntilOneEnds()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token, new AdminSettings { Options = static options => options.MaximumWatches = 1 });
		Session alice = await host.OpenShellAsync("alice", Token);
		ISshSessionWatch first = await WatchAsync(host, alice);

		await Assert.ThrowsAsync<SshAdministrationDeniedException>(async () => await host.Administration.WatchAsync(Ops, alice.Id, Token));
		await first.DisposeAsync();

		await using ISshSessionWatch second = await WatchAsync(host, alice);
		Assert.Equal(SshAuditOutcome.Denied, host.Audit.Administration[1].Outcome);
	}

	private async Task<ISshSessionWatch> WatchAsync(AdminHost host, Session session)
	{
		ISshSessionWatch? watch = await host.Administration.WatchAsync(Ops, session.Id, Token);

		Assert.NotNull(watch);

		return watch;
	}

	private static int ListeningSockets()
	{
		HashSet<string> own =
		[
			.. Directory.GetFileSystemEntries("/proc/self/fd")
				.Select(static path => new FileInfo(path).LinkTarget ?? string.Empty)
				.Where(static target => target.StartsWith("socket:[", StringComparison.Ordinal))
				.Select(static target => target["socket:[".Length..^1]),
		];
		IEnumerable<string> tcp = File.ReadLines("/proc/net/tcp").Concat(File.ReadLines("/proc/net/tcp6"))
			.Select(static line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
			.Where(static fields => fields[3] == "0A")
			.Select(static fields => fields[9]);
		IEnumerable<string> unix = File.ReadLines("/proc/net/unix")
			.Select(static line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
			.Where(static fields => fields[3] == "00010000")
			.Select(static fields => fields[6]);

		return tcp.Concat(unix).Count(own.Contains);
	}
}
