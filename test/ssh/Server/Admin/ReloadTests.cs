// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Admin.Doubles;
using GoldBull.Ssh.Server.Features;

namespace GoldBull.Ssh.Server.Admin;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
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
