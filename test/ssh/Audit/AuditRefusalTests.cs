// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Audit.Tests.Doubles;
using GoldBull.Ssh.Sftp.Client;

namespace GoldBull.Ssh.Audit.Tests;

/// <summary>
/// An operation whose event cannot be taken is not carried out, on either side. The sinks are called without the trail,
/// so that each failure is known before the operation it is about.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(SessionGroup.NAME)]
public sealed class AuditRefusalTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuditRefusalTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	private static FailingSink FailingAt(string type) => new() { Of = item => item.Type == type, Fail = true };

	private static AuditSettings Server(FailingSink sink) => new() { Sinks = [sink], WithoutTrail = true };

	private static AuditSettings Client(FailingSink sink) => new() { ClientSink = sink, WithoutTrail = true };

	[Theory]
	[InlineData(SshAuditEventTypes.CONNECTION)]
	[InlineData(SshAuditEventTypes.KEY_EXCHANGE)]
	[InlineData(SshAuditEventTypes.AUTHENTICATION)]
	[Trait("Case", "TC-FEAT-030")]
	public async Task ServerThatCannotRecordTheLogin_LetsNobodyIn(string type)
	{
		await using AuditHost host = await AuditHost.StartAsync(Server(FailingAt(type)), Token);

		await Assert.ThrowsAnyAsync<SshException>(async () => await host.ConnectAsync(Token));
	}

	[Theory]
	[InlineData(SshAuditEventTypes.CONNECTION)]
	[InlineData(SshAuditEventTypes.KEY_EXCHANGE)]
	[InlineData(SshAuditEventTypes.AUTHENTICATION)]
	[Trait("Case", "TC-FEAT-030")]
	public async Task ClientThatCannotRecordTheLogin_DoesNotConnect(string type)
	{
		await using AuditHost host = await AuditHost.StartAsync(Client(FailingAt(type)), Token);

		await Assert.ThrowsAnyAsync<SshException>(async () => await host.ConnectAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-030")]
	public async Task ServerThatCannotRecordTheChannel_RefusesIt()
	{
		await using AuditHost host = await AuditHost.StartAsync(Server(FailingAt(SshAuditEventTypes.CHANNEL)), Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await connection.OpenChannelAsync("session", cancellationToken: Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-030")]
	public async Task ServerThatCannotRecordTheSubsystem_DoesNotStartIt()
	{
		await using AuditHost host = await AuditHost.StartAsync(Server(FailingAt(SshAuditEventTypes.SUBSYSTEM)), Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);

		await Assert.ThrowsAnyAsync<SshException>(async () => await host.Sftp.OpenAsync(connection, Token));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-030")]
	public async Task ServerThatCannotRecordTheFileOperation_DoesNotCarryItOut()
	{
		await using AuditHost host = await AuditHost.StartAsync(Server(FailingAt(SshAuditEventTypes.FILE_OPERATION)), Token);
		string victim = Path.Combine(host.Root, "victim");
		await File.WriteAllTextAsync(victim, "x", Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);
		await using ISshSftpClient files = await host.Sftp.OpenAsync(connection, Token);

		await Assert.ThrowsAnyAsync<SshException>(async () => await files.RemoveFileAsync("/victim", Token));

		Assert.True(File.Exists(victim));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-030")]
	public async Task ServerThatCannotRecordTheForwarding_DoesNotOpenIt()
	{
		await using AuditHost host = await AuditHost.StartAsync(Server(FailingAt(SshAuditEventTypes.FORWARDING)), Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => AuditHost.EchoThroughForwardingAsync(connection, "ping"u8.ToArray(), Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-030")]
	public async Task ClientThatCannotRecordTheChannel_DoesNotOpenIt()
	{
		await using AuditHost host = await AuditHost.StartAsync(Client(FailingAt(SshAuditEventTypes.CHANNEL)), Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);

		await Assert.ThrowsAnyAsync<SshException>(async () => await connection.OpenChannelAsync("session", cancellationToken: Token));

		Assert.Empty(Assert.Single(host.Connections.List()).Channels);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-030")]
	public async Task ClientThatCannotRecordTheCommand_DoesNotSendIt()
	{
		await using AuditHost host = await AuditHost.StartAsync(Client(FailingAt(SshAuditEventTypes.COMMAND)), Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);
		await using ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);

		await Assert.ThrowsAnyAsync<SshException>(async () => await AuditHost.ExecAsync(channel, Commands.WAIT, Token));

		Assert.Empty(host.Commands.Started);
	}
}
