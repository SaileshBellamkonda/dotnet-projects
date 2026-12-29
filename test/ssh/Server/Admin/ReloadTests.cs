// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Server.Admin.Doubles;
using GoldBull.Ssh.Server.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Ssh.Server.Admin;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReloadTests : AdminTestBase
{
	[Fact]
	[Trait("Case", "TC-ADMIN-015")]
	public async Task Reload_AppliesToNewConnectionsOnly()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		ISshConnection old = await host.ConnectAsync("alice", Token);
		string cipher = old.Algorithms.CipherClientToServer;
		host.Next = new ServerConfiguration
		{
			HostKey = host.NewHostKey,
			Denies = static request => request.RequestName == "exec",
			Extra = server => server.ConfigureAlgorithms(algorithms => algorithms.RemoveCipher(AdminHost.OWNER, cipher)),
		};

		await host.Administration.ReloadAsync(Ops, Token);

		ISshConnection fresh = await host.ConnectAsync("bob", Token, host.NewHostKey);
		Assert.NotEqual(cipher, fresh.Algorithms.CipherClientToServer);
		Assert.False(await AdminHost.ExecAsync(fresh, Token));
		await old.RequestKeyExchangeAsync(Token);
		Assert.True(await AdminHost.ExecAsync(old, Token));
		Assert.Equal(cipher, old.Algorithms.CipherClientToServer);
		SshAuditEvent reloaded = Assert.Single(await host.Audit.WaitForAsync(1, Token));
		Assert.Equal(SshAdministrationAuditActions.RELOAD, reloaded.Action);
		Assert.Equal(SshAuditOutcome.Success, reloaded.Outcome);
	}

	[Theory]
	[InlineData("host-key", "cannot read the host key")]
	[InlineData("algorithm", "gone@example.com")]
	[InlineData("limit", "MaximumChannels")]
	[Trait("Case", "TC-ADMIN-016")]
	public async Task BadConfiguration_FailsWithTheReasonAndTheOldOneStays(string fault, string reason)
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		host.Next = new ServerConfiguration { HostKey = host.NewHostKey, Extra = server => Break(server, fault) };

		SshServerReloadException failure = await Assert.ThrowsAsync<SshServerReloadException>(async () => await host.Administration.ReloadAsync(Ops, Token));

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
		ISshConnection connection = await host.ConnectAsync("alice", Token);
		Assert.True(await AdminHost.ExecAsync(connection, Token));
		SshAuditEvent reloaded = Assert.Single(await host.Audit.WaitForAsync(1, Token));
		Assert.Equal(SshAuditOutcome.Failure, reloaded.Outcome);
	}

	[Fact]
	[Trait("Case", "TC-ADMIN-017")]
	public async Task ConnectionsDuringAFailedReload_SeeTheWholeOldConfiguration()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		host.Next = new ServerConfiguration
		{
			HostKey = host.NewHostKey,
			Denies = static request => request.RequestName == "exec",
			Extra = static server => Break(server, "limit"),
		};

		Task reload = Assert.ThrowsAsync<SshServerReloadException>(async () => await host.Administration.ReloadAsync(Ops, Token));
		bool last;

		do
		{
			last = reload.IsCompleted;
			await using ISshConnection connection = await host.ConnectAsync("alice", Token);
			Assert.True(await AdminHost.ExecAsync(connection, Token));
		}
		while (!last);

		await reload;
	}

	// A configuration that leaves separation or accounts out would run later logins in the server's process and identity.
	[Theory]
	[InlineData(true, false, false)]
	[InlineData(false, true, false)]
	[InlineData(true, true, true)]
	[Trait("Case", "TC-ADMIN-016")]
	public async Task Reload_ThatChangesAccountsOrSeparation_IsRefused(bool separated, bool separatedNext, bool accountsNext)
	{
		Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsWindows(), "A separated server runs on Linux and Windows.");
		await using AdminHost host = await AdminHost.StartAsync(Token, new AdminSettings { Separated = separated });
		host.Next = new ServerConfiguration
		{
			HostKey = host.NewHostKey,
			Separated = separatedNext,
			Extra = accountsNext ? static server => server.Services.AddSingleton<ISshAccountProvider>(new AnyAccount()) : null,
		};

		SshServerReloadException failure = await Assert.ThrowsAsync<SshServerReloadException>(async () => await host.Administration.ReloadAsync(Ops, Token));

		Assert.Contains("operating system accounts or is separated", failure.Message, StringComparison.Ordinal);
		SshAuditEvent reloaded = Assert.Single(host.Audit.Administration);
		Assert.Equal((SshAdministrationAuditActions.RELOAD, SshAuditOutcome.Failure), (reloaded.Action, reloaded.Outcome));
		ISshConnection connection = await host.ConnectAsync("alice", Token);
		Assert.True(await AdminHost.ExecAsync(connection, Token));
	}

	// A configuration that is checked and then dropped must not look like one that is in use.
	[Theory]
	[InlineData("drains")]
	[InlineData("stopped")]
	[InlineData("drains-while-recording")]
	[Trait("Case", "TC-ADMIN-028")]
	public async Task Reload_OfAServerThatDrainsOrStops_Fails(string when)
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		host.Next = new ServerConfiguration { HostKey = host.NewHostKey };
		Task ending = Task.CompletedTask;

		// An open session keeps the drain under way.
		_ = await host.OpenShellAsync("alice", Token);
		using CancellationTokenSource deadline = new();

		if (when == "drains")
		{
			ending = host.Administration.DrainAsync(Ops, deadline.Token).AsTask();
		}
		else if (when == "stopped")
		{
			await StopAsync(new CancellationToken(canceled: true));
		}
		else
		{
			host.Audit.Writing = written =>
			{
				if (written.Action == SshAdministrationAuditActions.RELOAD && written.Outcome == SshAuditOutcome.Success)
				{
					ending = StopAsync(deadline.Token);
				}
			};
		}

		SshServerReloadException failure = await Assert.ThrowsAsync<SshServerReloadException>(async () => await host.Administration.ReloadAsync(Ops, Token));

		Assert.Contains("drains or stops", failure.Message, StringComparison.Ordinal);
		SshAuditOutcome[] outcomes = [.. host.Audit.Administration.Where(static item => item.Action == SshAdministrationAuditActions.RELOAD).Select(static item => item.Outcome)];
		Assert.Equal(when == "drains-while-recording" ? [SshAuditOutcome.Success, SshAuditOutcome.Failure] : [SshAuditOutcome.Failure], outcomes);
		await deadline.CancelAsync();
		await Task.WhenAny(ending).WaitAsync(Token);

		async Task StopAsync(CancellationToken cancellationToken)
		{
			foreach (IHostedService service in host.Services)
			{
				await service.StopAsync(cancellationToken);
			}
		}
	}

	// The start reads the host's own setup, so a configuration accepted before it would be silently lost.
	[Fact]
	[Trait("Case", "TC-ADMIN-029")]
	public async Task Reload_BeforeTheFirstStart_Fails()
	{
		await using AdminHost host = AdminHost.Create(new AdminSettings());
		host.Next = new ServerConfiguration { HostKey = host.NewHostKey };

		SshServerReloadException failure = await Assert.ThrowsAsync<SshServerReloadException>(async () => await host.Administration.ReloadAsync(Ops, Token));

		Assert.Contains("has not started", failure.Message, StringComparison.Ordinal);
		SshAuditEvent reloaded = Assert.Single(await host.Audit.WaitForAsync(1, Token));
		Assert.Equal(SshAuditOutcome.Failure, reloaded.Outcome);
		await host.StartServicesAsync(Token);
		ISshConnection connection = await host.ConnectAsync("alice", Token);
		Assert.True(await AdminHost.ExecAsync(connection, Token));
	}

	// A reload must not give a locked out source a fresh start.
	[Fact]
	[Trait("Case", "TC-ADMIN-025")]
	public async Task LockoutOfASource_OutlastsAReload()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token, new AdminSettings
		{
			Extra = static server => server.UpdateDefenceOptions(AdminHost.OWNER, static defence => defence.LockoutFailures = 1),
		});
		await Assert.ThrowsAnyAsync<Exception>(async () => await host.ConnectAsync("alice", Token, password: new FixedPassword("wrong")));
		await Assert.ThrowsAnyAsync<Exception>(async () => await host.ConnectAsync("alice", Token));

		await host.Administration.ReloadAsync(Ops, Token);

		await Assert.ThrowsAnyAsync<Exception>(async () => await host.ConnectAsync("alice", Token));
	}

	// What a configuration made is released once nothing uses it any more.
	[Fact]
	[Trait("Case", "TC-ADMIN-026")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The container that makes them disposes them, which is under test.")]
	public async Task ReplacedConfiguration_IsDisposedAfterItsLastConnection()
	{
		await using AdminHost host = await AdminHost.StartAsync(Token);
		DisposableRedactor first = new();
		DisposableRedactor second = new();
		host.Next = host.Next with { Extra = server => server.UseCommandRedactor(AdminHost.OWNER, "first", _ => first) };
		await host.Administration.ReloadAsync(Ops, Token);
		ISshConnection held = await host.ConnectAsync("alice", Token);
		host.Next = host.Next with { Extra = server => server.UseCommandRedactor(AdminHost.OWNER, "second", _ => second) };

		await host.Administration.ReloadAsync(Ops, Token);

		Assert.False(first.Disposed.IsCompleted);
		await held.DisposeAsync();
		await first.Disposed.WaitAsync(Token);
		Assert.False(second.Disposed.IsCompleted);
	}

	private sealed class AnyAccount : ISshAccountProvider
	{
		public ValueTask<SshAccount?> FindAsync(string userName, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<SshAccount?>(null);
	}

	private sealed class DisposableRedactor : ISshCommandRedactor, IDisposable
	{
		private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Disposed => _disposed.Task;

		public string Redact(string command) => command;

		public void Dispose() => _disposed.TrySetResult();
	}

	private static void Break(ISshServerBuilder server, string fault)
	{
		switch (fault)
		{
			case "host-key":
				server.AddHostKey(AdminHost.OWNER, "unreadable", static _ => throw new IOException("cannot read the host key"));
				break;

			case "algorithm":
				SshFeatureOperations.Update(server, AdminHost.OWNER, SshFeatureSeams.CIPHER, "gone@example.com", SshFeatureScope.Builder);
				break;

			default:
				server.ConfigureTransport(static transport => transport.UpdateLimits(AdminHost.OWNER, static limits => limits.MaximumChannels = -1));
				break;
		}
	}
}
