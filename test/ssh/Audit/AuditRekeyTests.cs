// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Audit.Tests.Doubles;

namespace GoldBull.Ssh.Audit.Tests;

/// <summary>A server records every key exchange of a connection, not only the first.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(SessionGroup.NAME)]
public sealed class AuditRekeyTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuditRekeyTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	private static bool IsExchange(SshAuditEvent item) => item.Type == SshAuditEventTypes.KEY_EXCHANGE;

	[Fact]
	[Trait("Case", "TC-AUDIT-042")]
	public async Task EveryReExchange_IsRecordedWithItsAlgorithms()
	{
		RecordingSink sink = new();
		await using AuditHost host = await AuditHost.StartAsync(new AuditSettings { Sinks = [sink], WithoutTrail = true }, Token);

		await using (ISshConnection connection = await host.ConnectAsync(Token))
		{
			await connection.RequestKeyExchangeAsync(Token);
			await connection.RequestKeyExchangeAsync(Token);
			await connection.DisconnectAsync(cancellationToken: Token);
		}

		IReadOnlyList<SshAuditEvent> events = await sink.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		SshAuditEvent[] exchanges = [.. events.Where(IsExchange)];
		Assert.Equal(3, exchanges.Length);
		Assert.All(exchanges, static item => Assert.Equal(SshAuditOutcome.Success, item.Outcome));
		Assert.All(exchanges, static item => Assert.NotNull(item.Algorithms));
		Assert.All(exchanges, static item => Assert.Equal(AuditHost.USER, item.UserName ?? AuditHost.USER));
		Assert.Single(events.Select(static item => item.ConnectionId).Distinct());
		Assert.Equal(SshAuditEventTypes.DISCONNECT, events[^1].Type);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-043")]
	public async Task ReExchangeThatFails_IsRecordedAsAFailure()
	{
		RecordingSink sink = new();
		using BreakingKeyExchange exchange = new();
		AuditSettings settings = new()
		{
			Sinks = [sink],
			WithoutTrail = true,
			Server = builder => builder.ConfigureAlgorithms(exchange.Only),
			Client = builder => builder.ConfigureAlgorithms(exchange.Only),
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);
		exchange.Fail = true;

		await Assert.ThrowsAnyAsync<SshException>(async () => await connection.RequestKeyExchangeAsync(Token));

		IReadOnlyList<SshAuditEvent> events = await sink.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		SshAuditEvent[] exchanges = [.. events.Where(IsExchange)];
		Assert.Equal([SshAuditOutcome.Success, SshAuditOutcome.Failure], exchanges.Select(static item => item.Outcome));
		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, exchanges[1].DisconnectReason);
		Assert.Equal(SshAuditEventTypes.DISCONNECT, events[^1].Type);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-044")]
	public async Task ReExchangeThatCannotBeRecorded_EndsTheConnection()
	{
		FailingSink sink = new() { Of = IsExchange };
		await using AuditHost host = await AuditHost.StartAsync(new AuditSettings { Sinks = [sink], WithoutTrail = true }, Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);
		sink.Fail = true;

		// The exchange itself can finish before the server has asked its sinks.
		try
		{
			await connection.RequestKeyExchangeAsync(Token);
		}
		catch (SshException)
		{
		}

		await connection.Closed.WaitAsync(Token);
	}
}
