// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Audit.Tests.Doubles;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Sftp.Client;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Audit.Tests;

/// <summary>
/// The events of sessions: which there are, what they hold and what never gets into them, and how they reach sinks.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(SessionGroup.NAME)]
[Trait("Category", "Pending")]
public sealed class AuditEventTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuditEventTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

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
	[Trait("Case", "TC-AUDIT-001")]
	public async Task WholeSession_GivesOneEventForEveryStepInOrder()
	{
		RecordingSink sink = new();
		await using AuditHost host = await AuditHost.StartAsync(new AuditSettings { Sinks = [sink] }, Token);
		await File.WriteAllTextAsync(Path.Combine(host.Root, "victim"), "x", Token);

		await using (ISshConnection connection = await host.ConnectAsync(
			Token,
			new SshPasswordAuthenticationMethod(new FixedPassword("wrong")),
			new SshPasswordAuthenticationMethod(new FixedPassword(AuditHost.PASSWORD))))
		{
			await AuditHost.RunAsync(connection, "true", Token);
			await using ISshSftpClient files = await host.Sftp.OpenAsync(connection, Token);
			await AuditHost.EchoThroughForwardingAsync(connection, "ping"u8.ToArray(), Token);
			await files.RemoveFileAsync("/victim", Token);
			await connection.DisconnectAsync(cancellationToken: Token);
		}

		// Which policy decisions are events of their own, and whether a client asks for "none" first, are open to the libraries.
		SshAuditEvent[] events =
		[
			.. (await sink.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token))
				.Where(static item => item.Type != SshAuditEventTypes.POLICY_DECISION && item.Method != "none"),
		];
		string[] types = [.. events.Select(static item => item.Type)];

		Assert.Equal(12, types.Length);
		Assert.Equal(
			[
				SshAuditEventTypes.CONNECTION, SshAuditEventTypes.KEY_EXCHANGE, SshAuditEventTypes.AUTHENTICATION,
				SshAuditEventTypes.AUTHENTICATION, SshAuditEventTypes.CHANNEL, SshAuditEventTypes.COMMAND,
				SshAuditEventTypes.CHANNEL, SshAuditEventTypes.SUBSYSTEM,
			],
			types[..8]);
		// The channel that carries a forwarding and the forwarding are one action.
		Assert.Equal([SshAuditEventTypes.CHANNEL, SshAuditEventTypes.FORWARDING], types[8..10].Order(StringComparer.Ordinal));
		Assert.Equal([SshAuditEventTypes.FILE_OPERATION, SshAuditEventTypes.DISCONNECT], types[10..]);
		Assert.Equal([SshAuditOutcome.Failure, SshAuditOutcome.Success], events[2..4].Select(static item => item.Outcome));
		Assert.Equal("true", events[5].Target);
		Assert.Equal("sftp", events[7].Target);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-002")]
	public async Task DeniedCommandAndEndedSession_AreRecorded()
	{
		RecordingSink sink = new();
		AuditSettings settings = new()
		{
			Sinks = [sink],
			Denies = static request => request.RequestName == "exec",
			Server = static server =>
			{
				server.AddAdministration(AuditHost.OWNER);
				server.UseAdministrationAuthorizer(AuditHost.OWNER, new OnlyOps());
			},
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);
		await using ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.False(await AuditHost.ExecAsync(channel, "shutdown", Token));
		string session = Assert.Single(host.Connections.List()).ConnectionId;
		Assert.True(await host.Administration.TerminateAsync(new SshAdminPrincipal(OnlyOps.NAME), session, cancellationToken: Token));

		IReadOnlyList<SshAuditEvent> events = await sink.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		SshAuditEvent denial = Assert.Single(events, static item => item.Type == SshAuditEventTypes.POLICY_DECISION && item.Outcome == SshAuditOutcome.Denied);
		Assert.Equal(AuditHost.USER, denial.UserName);
		Assert.Equal("shutdown", denial.Target);
		Assert.Equal(session, denial.ConnectionId);
		SshAuditEvent action = Assert.Single(events, static item => item.Type == SshAuditEventTypes.ADMINISTRATION);
		Assert.Equal(SshAdministrationAuditActions.TERMINATE, action.Action);
		Assert.Equal(OnlyOps.NAME, action.UserName);
		Assert.Equal(session, action.Target);
		Assert.Equal(SshAuditOutcome.Success, action.Outcome);
		Assert.Empty(host.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-003")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Each key owns the key it is given.")]
	public async Task PublicKeyAttempts_NameUserMethodSourceResultAndKey()
	{
		using SshEcdsaPrivateKey wrong = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		using SshEcdsaPrivateKey right = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		RecordingSink sink = new();
		AuditSettings settings = new()
		{
			Sinks = [sink],
			Server = builder => builder.ConfigureAuthentication(
				authentication => authentication.UseAuthorizedKeyStore(AuditHost.OWNER, new AuthorizedKeys(right.PublicKey))),
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);

		await using ISshConnection connection = await host.ConnectAsync(Token, new SshPublicKeyAuthenticationMethod(wrong, right));

		IReadOnlyList<SshAuditEvent> events = await sink.WaitAsync(
			static seen => seen.Any(static item => item.Method == "publickey" && item.Outcome == SshAuditOutcome.Success), Token);
		SshAuditEvent[] attempts = [.. events.Where(static item => item.Method == "publickey")];
		Assert.Equal([SshAuditOutcome.Failure, SshAuditOutcome.Success], attempts.Select(static item => item.Outcome));
		Assert.Equal([Fingerprint(wrong.PublicKey), Fingerprint(right.PublicKey)], attempts.Select(static item => item.KeyFingerprint));
		Assert.All(attempts, static item =>
		{
			Assert.Equal(SshAuditEventTypes.AUTHENTICATION, item.Type);
			Assert.Equal(AuditHost.USER, item.UserName);
			Assert.Equal(InMemoryListener.Source, item.RemoteEndPoint);
		});

		static string Fingerprint(SshPublicKey key) => "SHA256:" + Convert.ToBase64String(SHA256.HashData(key.Blob.Span)).TrimEnd('=');
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-004")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns the key it is given.")]
	public async Task Secrets_AppearInNoEventInAnyForm()
	{
		const string PASSWORD = "canary-password-7f3a";
		const string WRONG = "canary-wrong-91bd";
		const string ANSWER = "canary-answer-5c1e";
		const string PASSPHRASE = "canary-passphrase-d042";
		const string DATA = "canary-channel-data-66aa";
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		byte[] secret = key.ExportParameters(includePrivateParameters: true).D!;
		using SshEcdsaPrivateKey plain = new(ECDsa.Create(key.ExportParameters(includePrivateParameters: true)));
		RecordingSink server = new();
		RecordingSink client = new();
		AuditSettings settings = new()
		{
			Sinks = [server],
			ClientSink = client,
			Password = PASSWORD,
			Server = builder =>
			{
				builder.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(AuditHost.OWNER, new AuthorizedKeys(plain.PublicKey)));
				builder.UseInteractiveAuthenticator(AuditHost.OWNER, new OneQuestion(ANSWER));
			},
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);
		string file = SshPrivateKeyFile.Write(plain, new SshPrivateKeyWriteOptions { Passphrase = PASSPHRASE.AsMemory() });
		using ISshPrivateKey loaded = SshPrivateKeyFile.Parse(file, host.Registry, PASSPHRASE);

		await using (ISshConnection first = await host.ConnectAsync(
			Token,
			new SshPasswordAuthenticationMethod(new FixedPassword(WRONG)),
			new SshKeyboardInteractiveAuthenticationMethod(new FixedAnswer(ANSWER))))
		{
			await first.DisconnectAsync(cancellationToken: Token);
		}

		await using (ISshConnection second = await host.ConnectAsync(Token, new SshPasswordAuthenticationMethod(new FixedPassword(PASSWORD))))
		{
			await second.DisconnectAsync(cancellationToken: Token);
		}

		await using (ISshConnection third = await host.ConnectAsync(Token, new SshPublicKeyAuthenticationMethod(loaded)))
		{
			await AuditHost.EchoThroughForwardingAsync(third, Encoding.UTF8.GetBytes(DATA), Token);
			await third.DisconnectAsync(cancellationToken: Token);
		}

		IReadOnlyList<SshAuditEvent> events = await server.WaitAsync(
			static seen => seen.Count(static item => item.Type == SshAuditEventTypes.DISCONNECT) == 3, Token);
		string text = string.Join('\n', events.Concat(client.Events).Select(RecordingSink.Render));
		Assert.Contains(AuditHost.USER, text, StringComparison.Ordinal);
		Assert.Contains(events, static item => item.Method == "keyboard-interactive" && item.Outcome == SshAuditOutcome.Success);
		Assert.Contains(events, static item => item.Method == "password" && item.Outcome == SshAuditOutcome.Failure);
		Assert.Contains(events, static item => item.Method == "publickey" && item.Outcome == SshAuditOutcome.Success);
		Assert.Contains(client.Events, static item => item.Type == SshAuditEventTypes.CONNECTION);

		foreach (byte[] canary in new[] { PASSWORD, WRONG, ANSWER, PASSPHRASE, DATA }.Select(Encoding.UTF8.GetBytes).Append(secret))
		{
			Assert.DoesNotContain(Encoding.UTF8.GetString(canary), text, StringComparison.Ordinal);
			Assert.DoesNotContain(Convert.ToBase64String(canary).TrimEnd('='), text, StringComparison.Ordinal);
			Assert.DoesNotContain(Convert.ToHexString(canary), text, StringComparison.OrdinalIgnoreCase);
		}
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-005")]
	public async Task TwoConnections_CarryUtcTimeTheirOwnIdentifierAndRisingNumbers()
	{
		ManualTimeProvider clock = new();
		clock.Advance(TimeSpan.FromDays(20_000));
		RecordingSink sink = new();
		await using AuditHost host = await AuditHost.StartAsync(new AuditSettings { Sinks = [sink], TimeProvider = clock }, Token);
		await using ISshConnection first = await host.ConnectAsync(Token);
		await using ISshConnection second = await host.ConnectAsync(Token);

		await Task.WhenAll(AuditHost.RunAsync(first, "first", Token), AuditHost.RunAsync(second, "second", Token));

		IReadOnlyList<SshAuditEvent> events = await sink.WaitAsync(
			static seen => seen.Count(static item => item.Type == SshAuditEventTypes.COMMAND) == 2, Token);
		SshAuditEvent[] commands = [.. events.Where(static item => item.Type == SshAuditEventTypes.COMMAND)];
		Assert.NotEqual(commands[0].ConnectionId, commands[1].ConnectionId);
		Assert.Equal(2, events.Select(static item => item.ConnectionId).Distinct().Count());
		Assert.Equal(Enumerable.Range(1, events.Count).Select(static number => (long)number), events.Select(static item => item.Sequence));
		Assert.All(events, item =>
		{
			Assert.Equal(clock.GetUtcNow(), item.Time);
			Assert.Equal(TimeSpan.Zero, item.Time.Offset);
		});
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-013")]
	public async Task SeveralSinks_EachGetEveryEventInTheSameOrder()
	{
		RecordingSink first = new();
		RecordingSink slow = new(TimeSpan.FromMilliseconds(50));
		RecordingSink third = new();
		await using AuditHost host = await AuditHost.StartAsync(new AuditSettings { Sinks = [first, slow, third] }, Token);

		await using (ISshConnection connection = await host.ConnectAsync(Token))
		{
			await AuditHost.RunAsync(connection, "true", Token);
			await connection.DisconnectAsync(cancellationToken: Token);
		}

		IReadOnlyList<SshAuditEvent> expected = await first.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		Assert.InRange(expected.Count, 5, 100);

		foreach (RecordingSink sink in new[] { slow, third })
		{
			IReadOnlyList<SshAuditEvent> events = await sink.WaitAsync(seen => seen.Count >= expected.Count, Token);
			Assert.Equal(expected.Select(static item => (item.Sequence, item.Type)), events.Select(static item => (item.Sequence, item.Type)));
		}
	}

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
	[Trait("Case", "TC-AUDIT-032")]
	public async Task Session_IsTracedAndMeasuredByAreaUnderOurNames()
	{
		ConcurrentDictionary<string, bool> traced = new(StringComparer.Ordinal);
		ConcurrentDictionary<string, bool> measured = new(StringComparer.Ordinal);
		using ActivityListener activities = new()
		{
			ShouldListenTo = static source => source.Name.StartsWith("GoldBull.Ssh.", StringComparison.Ordinal),
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = activity => traced[activity.Source.Name] = true,
		};
		ActivitySource.AddActivityListener(activities);
		using MeterListener meters = new();
		meters.InstrumentPublished = static (instrument, listener) =>
		{
			if (instrument.Meter.Name.StartsWith("GoldBull.Ssh.", StringComparison.Ordinal))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		meters.SetMeasurementEventCallback<long>((instrument, _, _, _) => measured[instrument.Meter.Name] = true);
		meters.SetMeasurementEventCallback<int>((instrument, _, _, _) => measured[instrument.Meter.Name] = true);
		meters.SetMeasurementEventCallback<double>((instrument, _, _, _) => measured[instrument.Meter.Name] = true);
		meters.Start();
		RecordingSink sink = new();

		await using (AuditHost host = await AuditHost.StartAsync(new AuditSettings { Sinks = [sink] }, Token))
		{
			await using ISshConnection connection = await host.ConnectAsync(Token);
			await AuditHost.RunAsync(connection, "true", Token);
			await AuditHost.EchoThroughForwardingAsync(connection, "ping"u8.ToArray(), Token);
			await using (ISshSftpClient files = await host.Sftp.OpenAsync(connection, Token))
			{
				using MemoryStream content = new(new byte[100_000]);
				Assert.Equal(100_000, await files.UploadAsync(content, "/upload", cancellationToken: Token));
			}

			await connection.DisconnectAsync(cancellationToken: Token);
			await sink.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		}

		// Connection, authentication and channel belong to the server; forwarding and transfer to their packages.
		foreach (string area in new[] { "GoldBull.Ssh.Server", "GoldBull.Ssh.Tunnels.Tcp", "GoldBull.Ssh.Sftp.Server" })
		{
			Assert.Contains(area, traced.Keys);
			Assert.Contains(area, measured.Keys);
		}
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

	[Fact]
	[Trait("Case", "TC-AUDIT-038")]
	public async Task EventTypeTurnedOff_IsNotRecordedAndTheChainHolds()
	{
		RecordingSink sink = new();
		AuditSettings settings = new()
		{
			Sinks = [sink],
			Trail = static options => options.ExcludedEventTypes.Add(SshAuditEventTypes.CHANNEL),
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);

		await using (ISshConnection connection = await host.ConnectAsync(Token))
		{
			await AuditHost.RunAsync(connection, "true", Token);
			await connection.DisconnectAsync(cancellationToken: Token);
		}

		IReadOnlyList<SshAuditEvent> events = await sink.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		Assert.Single(events, static item => item.Type == SshAuditEventTypes.COMMAND);
		Assert.DoesNotContain(events, static item => item.Type == SshAuditEventTypes.CHANNEL);
		Assert.Equal(SshAuditChainFault.None, SshAuditChainVerifier.Verify(sink.Records).Fault);
	}

	// Who logged in and what an administrator did are what a trail is kept for, so no configuration drops them.
	[Theory]
	[InlineData(SshAuditEventTypes.ADMINISTRATION)]
	[InlineData(SshAuditEventTypes.AUTHENTICATION)]
	[Trait("Case", "TC-AUDIT-038")]
	public async Task EventTypeThatIsAlwaysRecorded_CannotBeTurnedOff(string type)
	{
		SshAuditOptions options = new();
		options.ExcludedEventTypes.Add(type);
		AuditSettings settings = new()
		{
			Sinks = [new RecordingSink()],
			Trail = configured => configured.ExcludedEventTypes.Add(type),
		};

		Assert.Throws<ArgumentException>(() => new SshAuditTrail(options, [new RecordingSink()]));
		OptionsValidationException refused = await Assert.ThrowsAsync<OptionsValidationException>(async () =>
		{
			await using AuditHost host = await AuditHost.StartAsync(settings, Token);
		});

		Assert.Contains(refused.Failures, failure => failure.Contains(type, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-039")]
	public async Task SessionLifecycle_GivesOneEventForEachStepWithTheConnection()
	{
		RecordingSink sink = new();
		await using AuditHost host = await AuditHost.StartAsync(new AuditSettings { Sinks = [sink] }, Token);

		await using (ISshConnection connection = await host.ConnectAsync(Token))
		{
			await AuditHost.RunAsync(connection, "true", Token);
			await connection.DisconnectAsync(cancellationToken: Token);
		}

		IReadOnlyList<SshAuditEvent> events = await sink.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		SshAuditEvent connected = Assert.Single(events, static item => item.Type == SshAuditEventTypes.CONNECTION);
		SshAuditEvent authenticated = Assert.Single(events, static item => item.Type == SshAuditEventTypes.AUTHENTICATION && item.Outcome == SshAuditOutcome.Success);
		SshAuditEvent ran = Assert.Single(events, static item => item.Type == SshAuditEventTypes.COMMAND);
		SshAuditEvent ended = Assert.Single(events, static item => item.Type == SshAuditEventTypes.DISCONNECT);
		Assert.NotNull(connected.ConnectionId);
		Assert.Equal([connected.ConnectionId, connected.ConnectionId, connected.ConnectionId], new[] { authenticated.ConnectionId, ran.ConnectionId, ended.ConnectionId });
		Assert.True(connected.Sequence < authenticated.Sequence && authenticated.Sequence < ran.Sequence && ran.Sequence < ended.Sequence);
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
