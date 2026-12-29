// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

using static GoldBull.NetTiller.Protocol.NetConf.NetConfTestCapabilities;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of a change as one transaction (RFC 6241 sections 7.2, 7.5, 8.3 and 8.6), against the loopback server.</summary>
public sealed class NetConfTransactionTests
{
	private static readonly DeviceTarget _target = new("device.invalid") { DeviceType = "generic", Credentials = new("netops") { ClientCertificatePem = "c", ClientCertificateKeyPem = "k" } };

	private static readonly ListLoggerProvider _unread = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static NetConfEditRequest Change => new() { ConfigXml = CHANGE };

	private static ServiceProvider Provider(NetConfLoopbackConnector connector, ListLoggerProvider? log = null)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<INetConfConnector>(connector).AddLogging(log ?? _unread);
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseNetConfProtocol();
		return services.BuildServiceProvider();
	}

	/// <summary>Lock, edit, commit and unlock on a candidate, with a check and a save when asked.</summary>
	/// <param name="full">Whether validate and save-to-startup are asked for.</param>
	/// <param name="expected">The operations the device gets.</param>
	[Theory]
	[InlineData(false, "lock,edit-config,commit,unlock,close-session")]
	[InlineData(true, "lock,edit-config,validate,commit,unlock,copy-config,close-session")]
	public async Task OnACandidate(bool full, string expected)
	{
		ArgumentNullException.ThrowIfNull(expected);
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);

		NetConfResult result = await provider.GetRequiredService<INetConfClient>().ApplyChangeAsync(_target, Change with { Validate = full, SaveToStartup = full }, Token);

		Assert.Empty(result.Errors);
		Assert.Equal(expected.Split(','), Operations(connector.Server));
		Assert.Contains("new", connector.Server.Datastores.Read("running"), StringComparison.Ordinal);
		Assert.Equal(full, connector.Server.Datastores.Read("startup").Contains("new", StringComparison.Ordinal));
		Assert.Null(connector.Server.Locks.Owner("candidate"));
	}

	/// <summary>Running only: lock running, edit with rollback-on-error when the device has it, unlock.</summary>
	/// <param name="rollback">Whether the device has rollback-on-error.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task OnRunning(bool rollback)
	{
		await using NetConfLoopbackConnector connector = rollback ? Connector("writable-running:1.0", "rollback-on-error:1.0") : Connector("writable-running:1.0");
		await using ServiceProvider provider = Provider(connector);

		_ = await provider.GetRequiredService<INetConfClient>().ApplyChangeAsync(_target, Change with { Target = NetConfDatastore.Running }, Token);

		Assert.Equal(["lock", "edit-config", "unlock", "close-session"], Operations(connector.Server));
		Assert.Equal(rollback, connector.Server.Log.Any(static entry => entry.Text.Contains("rollback-on-error</", StringComparison.Ordinal)));
		Assert.Contains("new", connector.Server.Datastores.Read("running"), StringComparison.Ordinal);
	}

	/// <summary>A dry run returns the plan with the body as the redactor leaves it, and connects nothing.</summary>
	[Fact]
	public async Task DryRun_ReturnsThePlan()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);

		NetConfResult result = await provider.GetRequiredService<INetConfClient>().ApplyChangeAsync(
			_target, new() { ConfigXml = "<system xmlns=\"urn:example\"><password>canary-password-1</password></system>", DryRun = true, Validate = true }, Token);

		Assert.StartsWith("lock candidate\nedit-config candidate ", result.PlannedText, StringComparison.Ordinal);
		Assert.EndsWith("\nvalidate candidate\ncommit\nunlock candidate", result.PlannedText, StringComparison.Ordinal);
		Assert.DoesNotContain("canary-password-1", result.PlannedText, StringComparison.Ordinal);
		Assert.Equal(0, connector.Server.ConnectionsOpened);
	}

	/// <summary>An unlock that fails after the commit is a success with a warning, and the session is closed, which releases the lock.</summary>
	[Fact]
	public async Task AFailedUnlockAfterTheCommit_IsAWarning()
	{
		await using NetConfLoopbackConnector connector = Connector();
		connector.Server.SetReply("unlock", "<rpc-error xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><error-tag>operation-failed</error-tag><error-severity>error</error-severity></rpc-error>");
		using ListLoggerProvider log = new();
		await using ServiceProvider provider = Provider(connector, log);

		NetConfResult result = await provider.GetRequiredService<INetConfClient>().ApplyChangeAsync(_target, Change, Token);

		Assert.Equal(NetConfErrorSeverity.Warning, Assert.Single(result.Errors).Severity);
		Assert.Contains(log.Entries, static entry => entry.Level == LogLevel.Warning);
		Assert.Contains("new", connector.Server.Datastores.Read("running"), StringComparison.Ordinal);
		Assert.Null(connector.Server.Locks.Owner("candidate"));
	}

	/// <summary>The one-shot writes of the client, each on a session of its own.</summary>
	[Fact]
	public async Task TheOneShotWrites()
	{
		await using NetConfLoopbackConnector connector = Connector();
		NetConfLoopbackServer server = connector.Server;
		server.Datastores.Load("candidate", CHANGE);
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		_ = await client.ValidateAsync(_target, NetConfDatastore.Candidate, cancellationToken: Token);
		_ = await client.DiscardChangesAsync(_target, cancellationToken: Token);
		Assert.DoesNotContain("new", server.Datastores.Read("candidate"), StringComparison.Ordinal);
		server.Datastores.Load("running", CHANGE);
		_ = await client.CopyConfigAsync(_target, NetConfDatastore.Running, NetConfDatastore.Startup, cancellationToken: Token);
		Assert.Contains("new", server.Datastores.Read("startup"), StringComparison.Ordinal);
		_ = await client.DeleteConfigAsync(_target, cancellationToken: Token);
		Assert.Empty(server.Datastores.Read("startup"));
		await using (NetConfSession victim = await OpenAsync(connector))
		{
			_ = await client.KillSessionAsync(_target, victim.SessionId, cancellationToken: Token);
			_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => victim.GetAsync(cancellationToken: Token));
		}

		Assert.Equal(
			"discard-changes candidate",
			(await client.DiscardChangesAsync(_target, dryRun: true, Token)).PlannedText);
	}

	/// <summary>The writes of a held session, each a governed operation of its own.</summary>
	[Fact]
	public async Task TheWritesOfAHeldSession()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		await using INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(_target, Token);

		_ = await session.LockAsync(NetConfDatastore.Candidate, Token);
		_ = await session.EditConfigAsync(Change, Token);
		_ = await session.ValidateAsync(NetConfDatastore.Candidate, Token);
		_ = await session.CommitAsync(cancellationToken: Token);
		_ = await session.UnlockAsync(NetConfDatastore.Candidate, Token);
		_ = await session.DiscardChangesAsync(Token);
		NetConfResult planned = await session.EditConfigAsync(Change with { DryRun = true }, Token);

		Assert.StartsWith("edit-config candidate ", planned.PlannedText, StringComparison.Ordinal);
		Assert.Equal(["lock", "edit-config", "validate", "commit", "unlock", "discard-changes"], Operations(connector.Server));
		Assert.Contains("new", connector.Server.Datastores.Read("running"), StringComparison.Ordinal);
	}
}
