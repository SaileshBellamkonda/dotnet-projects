// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Audit.Tests.Doubles;
using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Audit.Tests;

/// <summary>
/// That a change, a removal, a move or a lost tail shows in the chain.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(SessionGroup.NAME)]
public sealed partial class HashChainTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public HashChainTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	private static SshAuditEvent Event(int number) => new()
	{
		Type = SshAuditEventTypes.COMMAND,
		Time = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero).AddTicks(number),
		Outcome = SshAuditOutcome.Success,
		ConnectionId = "c1",
		UserName = "alice",
		Target = string.Create(CultureInfo.InvariantCulture, $"command {number}"),
	};

	private static SshAuditRecord[] Chain(int count, SshAuditChain? chain = null)
	{
		SshAuditChain into = chain ?? new SshAuditChain();

		return [.. Enumerable.Range(1, count).Select(number => into.Append(Event(number)))];
	}

	/// <summary>The canonical encoding, written apart from the library's.</summary>
	private static byte[] Canonical(SshAuditEvent item)
	{
		PeerDataWriter writer = new PeerDataWriter()
			.WriteUInt64((ulong)item.Sequence)
			.WriteString(item.Type)
			.WriteString(item.Time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture))
			.WriteByte((byte)item.Outcome);

		foreach (string? value in new[] { item.ConnectionId, item.UserName, item.RemoteEndPoint?.ToString(), item.LocalEndPoint?.ToString(), item.Method, item.KeyFingerprint, item.Action, item.Target })
		{
			Optional(writer, value);
		}

		writer.WriteBoolean(item.Algorithms is not null);

		if (item.Algorithms is { } algorithms)
		{
			writer.WriteString(algorithms.KeyExchange).WriteString(algorithms.HostKey)
				.WriteString(algorithms.CipherClientToServer).WriteString(algorithms.CipherServerToClient);
			Optional(writer, algorithms.MacClientToServer);
			Optional(writer, algorithms.MacServerToClient);
			writer.WriteString(algorithms.CompressionClientToServer).WriteString(algorithms.CompressionServerToClient);
		}

		writer.WriteBoolean(item.DisconnectReason is not null);

		if (item.DisconnectReason is { } reason)
		{
			writer.WriteUInt32((uint)reason);
		}

		writer.WriteUInt32((uint)item.Properties.Count);

		foreach ((string name, string value) in item.Properties.OrderBy(static property => property.Key, StringComparer.Ordinal))
		{
			writer.WriteString(name).WriteString(value);
		}

		return writer.ToArray();

		static void Optional(PeerDataWriter into, string? value)
		{
			into.WriteBoolean(value is not null);

			if (value is not null)
			{
				into.WriteString(value);
			}
		}
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-006")]
	public void EveryDigest_IsSha256OverTheCanonicalEncodingAndThePreviousDigest()
	{
		SshAuditChain chain = new();
		SshAuditRecord full = chain.Append(new SshAuditEvent
		{
			Type = SshAuditEventTypes.KEY_EXCHANGE,
			Time = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.FromHours(2)),
			Outcome = SshAuditOutcome.Denied,
			ConnectionId = "c1",
			UserName = "Zo\u00eb",
			RemoteEndPoint = new IPEndPoint(IPAddress.Parse("192.0.2.7"), 50000),
			LocalEndPoint = new IPEndPoint(IPAddress.IPv6Loopback, 22),
			Method = "publickey",
			KeyFingerprint = "SHA256:abc",
			Action = "open",
			Target = "/a",
			Algorithms = new SshNegotiatedAlgorithms
			{
				KeyExchange = "k",
				HostKey = "h",
				CipherClientToServer = "c1",
				CipherServerToClient = "c2",
				MacClientToServer = "m1",
				CompressionClientToServer = "none",
				CompressionServerToClient = "none",
			},
			DisconnectReason = SshDisconnectReason.ByApplication,
			Properties = new Dictionary<string, string> { ["b"] = "2", ["a"] = "1" },
		});
		SshAuditRecord[] records = [full, .. Chain(9, chain)];
		byte[] previous = [];

		Assert.Equal(Enumerable.Range(1, 10).Select(static number => (long)number), records.Select(static record => record.Event.Sequence));

		foreach (SshAuditRecord record in records)
		{
			Assert.Equal(previous, record.Chain.PreviousDigest.ToArray());
			Assert.Equal(SHA256.HashData([.. Canonical(record.Event), .. previous]), record.Chain.Digest.ToArray());
			previous = record.Chain.Digest.ToArray();
		}

		Assert.Equal(10, chain.Head?.Sequence);
		Assert.Equal(previous, chain.Head?.Digest.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-007")]
	public void ChangedEvent_IsReportedAsTheFirstBreak()
	{
		SshAuditRecord[] records = Chain(10);
		SshAuditEvent original = records[3].Event;
		records[3] = records[3] with
		{
			Event = new SshAuditEvent
			{
				Type = original.Type,
				Sequence = original.Sequence,
				Time = original.Time,
				Outcome = original.Outcome,
				ConnectionId = original.ConnectionId,
				UserName = "mallory",
				Target = original.Target,
			},
		};

		SshAuditVerification result = SshAuditChainVerifier.Verify(records);

		Assert.Equal(new SshAuditVerification { Fault = SshAuditChainFault.Altered, Position = 4, Sequence = 4, LastIntactSequence = 3 }, result);
	}

	// The chain has no key, so a store that was rewritten holds together: only the head kept apart shows it.
	[Fact]
	[Trait("Case", "TC-AUDIT-007")]
	public void RebuiltChain_ShowsOnlyAgainstAHeadKeptApart()
	{
		SshAuditChain original = new();
		_ = Chain(10, original);
		SshAuditChain forger = new();
		SshAuditRecord[] rebuilt = [.. Enumerable.Range(1, 12).Select(number => forger.Append(Event(number == 4 ? 40 : number)))];

		Assert.Equal(SshAuditChainFault.None, SshAuditChainVerifier.Verify(rebuilt).Fault);
		Assert.Equal(
			new SshAuditVerification { Fault = SshAuditChainFault.NotLinked, Position = 10, Sequence = 10, LastIntactSequence = 0 },
			SshAuditChainVerifier.Verify(rebuilt, original.Head));
	}

	// A plug-in may keep the collection it put in an event, and a sink may get the event much later.
	[Fact]
	[Trait("Case", "TC-AUDIT-006")]
	public void PropertiesChangedAfterwards_DoNotChangeTheRecord()
	{
		Dictionary<string, string> properties = new() { ["a"] = "1" };
		SshAuditRecord record = new SshAuditChain().Append(Event(1) with { Properties = properties });

		properties["a"] = "2";

		Assert.Equal("1", record.Event.Properties["a"]);
		Assert.Equal(SshAuditChainFault.None, SshAuditChainVerifier.Verify([record]).Fault);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-006")]
	public void EventThatCannotBeEncoded_TakesNoPlaceInTheChain()
	{
		SshAuditChain chain = new();

		// A caller without nullable checks can put null into the properties.
		Dictionary<string, string> properties = new() { ["a"] = null! };

		Assert.Throws<ArgumentException>(() => chain.Append(Event(1) with { Properties = properties }));
		Assert.Null(chain.Head);
		Assert.Equal(1, chain.Append(Event(2)).Event.Sequence);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-008")]
	public void RemovedEvent_IsReportedAtTheEventThatFollowedIt()
	{
		SshAuditRecord[] records = Chain(10);

		SshAuditVerification result = SshAuditChainVerifier.Verify([.. records[..3], .. records[4..]]);

		Assert.Equal(new SshAuditVerification { Fault = SshAuditChainFault.NotLinked, Position = 4, Sequence = 5, LastIntactSequence = 3 }, result);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-009")]
	public void ReorderedOrInsertedEvent_BreaksTheChainThere()
	{
		SshAuditRecord[] records = Chain(10);

		SshAuditVerification swapped = SshAuditChainVerifier.Verify([.. records[..3], records[4], records[3], .. records[5..]]);
		SshAuditVerification copied = SshAuditChainVerifier.Verify([.. records[..4], records[3], .. records[4..]]);

		Assert.Equal(new SshAuditVerification { Fault = SshAuditChainFault.NotLinked, Position = 4, Sequence = 5, LastIntactSequence = 3 }, swapped);
		Assert.Equal(new SshAuditVerification { Fault = SshAuditChainFault.NotLinked, Position = 5, Sequence = 4, LastIntactSequence = 4 }, copied);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-010")]
	public void LostTail_ShowsOnlyAgainstAHeadKeptApart()
	{
		SshAuditChain chain = new();
		SshAuditRecord[] records = Chain(10, chain);
		SshAuditChainHead head = Assert.IsType<SshAuditChainHead>(chain.Head);

		SshAuditVerification alone = SshAuditChainVerifier.Verify(records[..8]);
		SshAuditVerification against = SshAuditChainVerifier.Verify(records[..8], head);

		Assert.Equal(new SshAuditVerification { Fault = SshAuditChainFault.None, LastIntactSequence = 8 }, alone);
		Assert.Equal(new SshAuditVerification { Fault = SshAuditChainFault.TailMissing, LastIntactSequence = 8 }, against);
		Assert.Equal(SshAuditChainFault.None, SshAuditChainVerifier.Verify(records, head).Fault);
	}

	// What an export that shortens values can still be checked for.
	[Fact]
	[Trait("Case", "TC-AUDIT-009")]
	public void LinksAlone_ShowWhatWasRemovedAndATailThatIsGone()
	{
		SshAuditChain chain = new();
		SshAuditChainPoint[] points =
		[
			.. Chain(10, chain).Select(static record => new SshAuditChainPoint(record.Event.Sequence, record.Chain.PreviousDigest, record.Chain.Digest)),
		];

		Assert.Equal(
			new SshAuditVerification { Fault = SshAuditChainFault.None, LastIntactSequence = 10 },
			SshAuditChainVerifier.VerifyLinks(points, chain.Head));
		Assert.Equal(
			new SshAuditVerification { Fault = SshAuditChainFault.NotLinked, Position = 4, Sequence = 5, LastIntactSequence = 3 },
			SshAuditChainVerifier.VerifyLinks([.. points[..3], .. points[4..]]));
		Assert.Equal(
			new SshAuditVerification { Fault = SshAuditChainFault.TailMissing, LastIntactSequence = 8 },
			SshAuditChainVerifier.VerifyLinks(points[..8], chain.Head));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-008")]
	public async Task EventASinkDidNotTake_ShowsAsAGapInWhatItStored()
	{
		DroppingSink sink = new("command 2");
		await using SshAuditTrail trail = new(new SshAuditOptions { FailurePolicy = SshAuditFailurePolicy.Continue }, [sink]);

		for (int number = 1; number <= 3; number++)
		{
			Assert.True(await trail.RecordAsync(Event(number), Token));
		}

		// The loss is reported in an event of its own, once the sink takes the third one.
		IReadOnlyList<SshAuditEvent> kept = await sink.Kept.WaitAsync(static events => events.Count == 3, Token);
		Assert.Equal(SshAuditEventTypes.EVENTS_LOST, kept[2].Type);
		Assert.Equal("1", kept[2].Properties["count"]);
		SshAuditChainHead head = Assert.IsType<SshAuditChainHead>(trail.Head);
		await trail.DisposeAsync();

		Assert.Equal(
			new SshAuditVerification { Fault = SshAuditChainFault.NotLinked, Position = 2, Sequence = 3, LastIntactSequence = 1 },
			SshAuditChainVerifier.Verify(sink.Kept.Records));

		// The store itself says what the events after the gap follow; the head vouches for them.
		SshAuditRecord next = sink.Kept.Records[1];
		SshAuditChainHead link = new() { Sequence = next.Event.Sequence - 1, Digest = next.Chain.PreviousDigest };
		Assert.Equal(
			new SshAuditVerification { Fault = SshAuditChainFault.None, LastIntactSequence = 4 },
			SshAuditChainVerifier.Verify([.. sink.Kept.Records.Skip(1)], head, link));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-011")]
	public async Task ConcurrentWriters_ShareNoPredecessor()
	{
		SshAuditChain chain = new();
		ConcurrentQueue<SshAuditRecord> written = new();

		await Task.WhenAll(Enumerable.Range(0, 20).Select(writer => Task.Run(
			() =>
			{
				for (int number = 0; number < 50; number++)
				{
					written.Enqueue(chain.Append(Event((writer * 50) + number)));
				}
			},
			Token)));

		SshAuditRecord[] records = [.. written.OrderBy(static record => record.Event.Sequence)];
		Assert.Equal(1000, records.Length);
		Assert.Equal(1000, records.Select(static record => Convert.ToHexString(record.Chain.PreviousDigest.Span)).Distinct().Count());
		Assert.Equal(new SshAuditVerification { Fault = SshAuditChainFault.None, LastIntactSequence = 1000 }, SshAuditChainVerifier.Verify(records));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-011")]
	public async Task EventsRecordedAtOnce_ReachEverySinkAsOneChain()
	{
		RecordingSink first = new();
		RecordingSink second = new();
		await using SshAuditTrail trail = new(new SshAuditOptions { QueueCapacity = 2000 }, [first, second]);
		Assert.Null(trail.Head);

		await Task.WhenAll(Enumerable.Range(0, 20).Select(writer => Task.Run(
			async () =>
			{
				for (int number = 0; number < 50; number++)
				{
					Assert.True(await trail.RecordAsync(Event((writer * 50) + number), Token));
				}
			},
			Token)));

		SshAuditChainHead head = Assert.IsType<SshAuditChainHead>(trail.Head);
		await trail.DisposeAsync();

		Assert.Equal(1000, head.Sequence);
		SshAuditVerification whole = new() { Fault = SshAuditChainFault.None, LastIntactSequence = 1000 };
		Assert.Equal(whole, SshAuditChainVerifier.Verify(first.Records, head));
		Assert.Equal(whole, SshAuditChainVerifier.Verify(second.Records, head));
	}

	[Theory]
	[Trait("Case", "TC-AUDIT-012")]
	[InlineData(0, 32)]
	[InlineData(5, 31)]
	[InlineData(5, 0)]
	public void HeadThatNoChainCouldHaveGiven_IsNotGoneOnFrom(long sequence, int length)
	{
		SshAuditChainHead head = new() { Sequence = sequence, Digest = new byte[length] };
		ServiceCollection services = new();
		services.AddSsh().ConfigureGovernance(governance => governance.AddAuditTrail(AuditHost.OWNER, options => options.ResumeFrom = head));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<ArgumentException>(() => new SshAuditChain(head));
		Assert.Throws<ArgumentException>(() => new SshAuditTrail(new SshAuditOptions { ResumeFrom = head }, []));
		Assert.Throws<OptionsValidationException>(() => provider.GetSshAuditRecorder());
		Assert.Throws<ArgumentException>(() => SshAuditChainVerifier.Verify([], head));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-012")]
	public void HeadThatIsGoneOnFrom_IsKeptAsItWas()
	{
		byte[] digest = [.. Enumerable.Repeat((byte)7, 32)];
		SshAuditChain chain = new(new SshAuditChainHead { Sequence = 5, Digest = digest });

		digest[0] = 0;

		Assert.Equal(5, chain.Head?.Sequence);
		SshAuditRecord next = chain.Append(Event(6));
		Assert.Equal(6, next.Event.Sequence);
		Assert.Equal(7, next.Chain.PreviousDigest.Span[0]);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-012")]
	public async Task RestartedServer_GoesOnWithTheSameChain()
	{
		SshAuditChain before = new();
		SshAuditRecord[] stored = Chain(5, before);
		RecordingSink sink = new();
		AuditSettings settings = new() { Sinks = [sink], Trail = options => options.ResumeFrom = before.Head };
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);

		await using (ISshConnection connection = await host.ConnectAsync(Token))
		{
			await AuditHost.RunAsync(connection, "true", Token);
			await connection.DisconnectAsync(cancellationToken: Token);
		}

		await sink.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		SshAuditRecord[] all = [.. stored, .. sink.Records];
		Assert.InRange(all.Length, 10, 100);
		Assert.Equal(6, all[5].Event.Sequence);
		Assert.Equal(new SshAuditVerification { Fault = SshAuditChainFault.None, LastIntactSequence = all.Length }, SshAuditChainVerifier.Verify(all));
	}

	/// <summary>Keeps every event but the one for a target, which it fails to take.</summary>
	private sealed class DroppingSink(string target) : ISshAuditSink
	{
		public RecordingSink Kept { get; } = new();

		public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default) =>
			auditEvent.Target == target
				? ValueTask.FromException(new IOException("The sink failed."))
				: Kept.WriteAsync(auditEvent, chain, cancellationToken);
	}
}
