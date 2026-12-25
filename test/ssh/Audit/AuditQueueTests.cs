// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Audit.Tests.Doubles;
using GoldBull.Ssh.Features;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Audit.Tests;

/// <summary>
/// What happens when a sink cannot keep up or fails, and what the trail adds to and takes from the sinks alone.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(SessionGroup.NAME)]
public sealed class AuditQueueTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuditQueueTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	private static SshAuditEvent Custom(string target = "item") => new()
	{
		Type = "custom@example.com",
		Time = DateTimeOffset.UnixEpoch,
		Outcome = SshAuditOutcome.Success,
		Target = target,
	};

	[Fact]
	[Trait("Case", "TC-AUDIT-014")]
	public async Task FullQueue_RefusesTheCommandByDefaultAndCountsTheLoss()
	{
		GatedSink sink = new();
		AuditSettings settings = new()
		{
			Sinks = [sink],
			Trail = static options =>
			{
				options.QueueCapacity = 5;
				options.ExcludedEventTypes.Add(SshAuditEventTypes.POLICY_DECISION);
			},
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);
		await using ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await FillAsync(host.Trail, 5);
		long lost = host.Trail.LostEvents;

		Assert.False(await AuditHost.ExecAsync(channel, Commands.WAIT, Token));

		Assert.Equal(lost + 1, host.Trail.LostEvents);
		Assert.Empty(host.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-015")]
	public async Task FullQueueUnderTheContinuingPolicy_RunsTheCommandAndReportsTheCount()
	{
		GatedSink sink = new();
		AuditSettings settings = new()
		{
			Sinks = [sink],
			Trail = static options =>
			{
				options.QueueCapacity = 5;
				options.FailurePolicy = SshAuditFailurePolicy.Continue;
				options.ExcludedEventTypes.Add(SshAuditEventTypes.POLICY_DECISION);
			},
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);
		await using ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await FillAsync(host.Trail, 5);
		long lost = host.Trail.LostEvents;

		Assert.True(await AuditHost.ExecAsync(channel, Commands.WAIT, Token));
		Assert.Equal(lost + 1, host.Trail.LostEvents);
		sink.Open();

		while (!sink.Events.Any(static item => item.Type == SshAuditEventTypes.EVENTS_LOST))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}

		SshAuditEvent report = Assert.Single(sink.Events, static item => item.Type == SshAuditEventTypes.EVENTS_LOST);
		Assert.Equal((lost + 1).ToString(CultureInfo.InvariantCulture), report.Properties["count"]);
		Assert.Equal(Commands.WAIT, Assert.Single(host.Commands.Started));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-016")]
	public async Task DefaultQueue_HoldsTenThousandAndDropsTheNext()
	{
		GatedSink sink = new();
		await using SshAuditTrail trail = new(new SshAuditOptions { FailurePolicy = SshAuditFailurePolicy.Continue }, [sink]);

		for (int count = 0; count < 10_001; count++)
		{
			Assert.True(await trail.RecordAsync(Custom(), Token));
		}

		Assert.Equal(10_000, trail.PendingEvents);
		Assert.Equal(1, trail.LostEvents);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-036")]
	public async Task SinkThatNeverReturns_DelaysNoSession()
	{
		GatedSink sink = new();
		AuditSettings settings = new() { Sinks = [sink], Trail = static options => options.FailurePolicy = SshAuditFailurePolicy.Continue };
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);

		for (int command = 0; command < 5; command++)
		{
			await AuditHost.RunAsync(connection, "true", Token);
		}

		await AuditHost.EchoThroughForwardingAsync(connection, RandomNumberGenerator.GetBytes(256 * 1024), Token);

		Assert.Equal(5, host.Commands.Started.Count);
		Assert.InRange(host.Trail.PendingEvents, 1, 10_000);
		Assert.Equal(1, sink.Calls);
		Assert.Empty(sink.Events);
	}

	// The trail learns that a sink fails only when it writes to it, so what it refuses is what comes after.
	[Theory]
	[InlineData(SshAuditFailurePolicy.Refuse)]
	[InlineData(SshAuditFailurePolicy.Continue)]
	[Trait("Case", "TC-FEAT-030")]
	public async Task SinkThatHasFailed_RefusesTheCommandOrCountsTheLossByPolicy(SshAuditFailurePolicy policy)
	{
		FailingSink sink = new();
		AuditSettings settings = new()
		{
			Sinks = [sink],
			Trail = options =>
			{
				options.FailurePolicy = policy;
				options.ExcludedEventTypes.Add(SshAuditEventTypes.POLICY_DECISION);
			},
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);
		await using ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await DrainAsync(host.Trail);
		sink.Fail = true;
		Assert.True(await host.Trail.RecordAsync(Custom(), Token));
		await DrainAsync(host.Trail);
		long lost = host.Trail.LostEvents;
		Assert.Equal(1, lost);
		bool ran = await AuditHost.ExecAsync(channel, Commands.WAIT, Token);

		Assert.Equal(policy == SshAuditFailurePolicy.Continue, ran);
		Assert.Equal(ran ? 1 : 0, host.Commands.Started.Count);
		await DrainAsync(host.Trail);
		Assert.Equal(lost + 1, host.Trail.LostEvents);
	}

	// Every sink has been handed all there is, so what was lost by now is counted.
	private async Task DrainAsync(SshAuditTrail trail)
	{
		while (trail.PendingEvents > 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}
	}

	[Fact]
	[Trait("Case", "TC-FEAT-030")]
	public async Task SinkThatFailsWithoutTheTrail_RefusesTheCommandItIsToldOf()
	{
		FailingSink sink = new();
		await using AuditHost host = await AuditHost.StartAsync(new AuditSettings { Sinks = [sink], WithoutTrail = true }, Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);
		await using ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		sink.Fail = true;

		Assert.False(await AuditHost.ExecAsync(channel, Commands.WAIT, Token));
		Assert.Empty(host.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-029")]
	public async Task RemovedSink_GetsNothingWhileTheOtherGetsTheSession()
	{
		RecordingSink kept = new();
		RecordingSink removed = new();
		AuditSettings settings = new()
		{
			Sinks = [kept, removed],
			Server = static server => server.ConfigureGovernance(static governance => governance.RemoveAuditSink(AuditHost.OWNER, "sink-1")),
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);

		await using (ISshConnection connection = await host.ConnectAsync(Token))
		{
			await AuditHost.RunAsync(connection, "true", Token);
			await connection.DisconnectAsync(cancellationToken: Token);
		}

		await kept.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		Assert.Empty(removed.Events);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-006")]
	public async Task RemovedTrail_LeavesTheSinksToTakeTheEventsThemselves()
	{
		RecordingSink sink = new();
		AuditSettings settings = new()
		{
			Sinks = [sink],
			Server = static server => server.ConfigureGovernance(static governance => governance.RemoveAuditTrail(AuditHost.OWNER)),
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);

		await using (ISshConnection connection = await host.ConnectAsync(Token))
		{
			await connection.DisconnectAsync(cancellationToken: Token);
		}

		await sink.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		Assert.Null(host.Services.GetService<SshAuditTrail>());
		Assert.Contains(
			host.Services.GetRequiredService<ISshFeatureCatalog>().History,
			static record => record.Seam == SshFeatureSeams.AUDIT_TRAIL && record.Action == SshFeatureAction.Removed);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-029")]
	public async Task SinkOfANamedBuilder_IsCalledByTheTrailOfThatName()
	{
		RecordingSink sink = new();
		ServiceCollection services = new();
		services.AddSsh("edge").ConfigureGovernance(governance =>
		{
			governance.AddAuditTrail(AuditHost.OWNER);
			governance.AddAuditSink(AuditHost.OWNER, "edge", sink);
		});
		await using ServiceProvider provider = services.BuildServiceProvider();

		ISshAuditRecorder? recorder = provider.GetSshAuditRecorder("edge");

		Assert.Same(provider.GetRequiredKeyedService<SshAuditTrail>("edge"), recorder);
		Assert.Null(provider.GetSshAuditRecorder());
		Assert.True(await recorder!.RecordAsync(Custom(), Token));
		await sink.WaitForAsync("custom@example.com", Token);
	}

	// Without the warning, events that are still queued when the process stops are gone without a trace.
	[Fact]
	[Trait("Case", "TC-AUDIT-040")]
	public async Task StoppingWithEventsNotTaken_LogsOneWarningWithTheirNumber()
	{
		using LogDouble log = new();
		SshAuditTrail trail = new(new SshAuditOptions(), [new GatedSink()], log);

		for (int count = 0; count < 3; count++)
		{
			Assert.True(await trail.RecordAsync(Custom("secret-target"), Token));
		}

		await trail.DisposeAsync();

		(int id, string text) = Assert.Single(log.Records);
		Assert.Equal(17603, id);
		Assert.Contains(" 3 ", text, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-target", text, StringComparison.Ordinal);
		Assert.Equal(3, trail.LostEvents);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-040")]
	public async Task StoppingWithEveryEventTaken_LogsNothing()
	{
		using LogDouble log = new();
		RecordingSink sink = new();
		SshAuditTrail trail = new(new SshAuditOptions(), [sink], log);
		Assert.True(await trail.RecordAsync(Custom(), Token));

		await trail.DisposeAsync();

		Assert.Empty(log.Records);
		Assert.Single(sink.Events);
	}

	private async Task FillAsync(SshAuditTrail trail, int capacity)
	{
		// The session so far fits, so nothing was refused yet.
		Assert.InRange(trail.PendingEvents, 1, capacity);
		Assert.Equal(0, trail.LostEvents);

		while (trail.PendingEvents < capacity)
		{
			Assert.True(await trail.RecordAsync(Custom(), Token));
		}
	}
}
