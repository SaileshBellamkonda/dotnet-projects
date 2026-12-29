// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using GoldBull.Ssh.Audit.Syslog.Tests.Doubles;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Server.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Audit.Syslog.Tests;

/// <summary>
/// The syslog export: the message, what cannot get into it, and the TLS and UDP transports.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class SyslogTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly X509Certificate2 _authority = TlsCollector.Authority();

	public SyslogTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_authority.Dispose();
		_timeout.Dispose();
	}

	private static SshSyslogOptions Options() => new()
	{
		Host = TlsCollector.Address.Host,
		EnterpriseNumber = 32473,
		HostName = "bastion.example",
		ApplicationName = "sshd",
		ProcessId = "42",
	};

	private static SshAuditEvent Event(string target = "uptime", string userName = "alice", SshAuditOutcome outcome = SshAuditOutcome.Failure, string type = SshAuditEventTypes.COMMAND) => new()
	{
		Type = type,
		Sequence = 1,
		Time = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero),
		Outcome = outcome,
		ConnectionId = "c1",
		UserName = userName,
		Target = target,
	};

	private static SyslogText Write(SshAuditEvent item, SshSyslogOptions? options = null) =>
		SyslogText.Parse(new SshSyslogMessageWriter(options ?? Options()).Write(item, chain: null, sequenceId: 1));

	[Fact]
	[Trait("Case", "TC-AUDIT-017")]
	public void Message_HasThePriorityAndTheFieldsInOrder()
	{
		SyslogText message = Write(Event());

		Assert.Equal("<85>1", message.PriorityAndVersion);
		Assert.Equal("2026-03-04T05:06:07.000000Z", message.Timestamp);
		Assert.Equal("bastion.example", message.HostName);
		Assert.Equal("sshd", message.ApplicationName);
		Assert.Equal("42", message.ProcessId);
		Assert.Equal("command", message.MessageId);
		Assert.Equal(["meta", "event@32473"], message.Elements.Select(static element => element.Id));
		Assert.Equal("uptime", message["event@32473"]["target"]);
		Assert.Equal("<86>1", Write(Event(outcome: SshAuditOutcome.Success)).PriorityAndVersion);
		Assert.Equal("<84>1", Write(Event(outcome: SshAuditOutcome.Denied)).PriorityAndVersion);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-018")]
	public void HeaderFields_AreCutAbsentOnesDashedAndOnlyPrintableAsciiKept()
	{
		SshSyslogOptions options = Options();
		options.HostName = new string('h', 300);
		options.ApplicationName = new string('a', 60);
		options.ProcessId = string.Empty;

		SyslogText message = Write(Event(type: "caf\u00e9@example.com"), options);

		Assert.Equal(new string('h', 255), message.HostName);
		Assert.Equal(new string('a', 48), message.ApplicationName);
		Assert.Equal("-", message.ProcessId);
		Assert.Equal("caf?@example.com", message.MessageId);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-019")]
	public void Timestamp_HasSixFractionDigitsAndUpperCaseLetters()
	{
		SshAuditEvent item = new()
		{
			Type = SshAuditEventTypes.COMMAND,
			Time = new DateTimeOffset(2016, 12, 31, 23, 59, 59, TimeSpan.Zero).AddTicks(1_234_567),
			Outcome = SshAuditOutcome.Success,
		};

		Assert.Equal("2016-12-31T23:59:59.123456Z", Write(item).Timestamp);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-020")]
	public async Task StructuredDataIdentifiers_CarryTheNumberAndNoNumberStopsTheStart()
	{
		SshAuditEvent item = new()
		{
			Type = SshAuditEventTypes.EVENTS_LOST,
			Time = DateTimeOffset.UnixEpoch,
			Outcome = SshAuditOutcome.Failure,
			Properties = new Dictionary<string, string> { ["count"] = "3" },
		};
		SshAuditChainLink link = new() { PreviousDigest = ReadOnlyMemory<byte>.Empty, Digest = new byte[32] };
		SshSyslogOptions unnumbered = Options();
		unnumbered.EnterpriseNumber = null;
		// Neither a client nor a server: nothing but the export can stop this host.
		ServiceCollection services = new();
		services.AddSsh().ConfigureGovernance(governance => governance.AddSyslogExport("tests", static options => options.Host = TlsCollector.Address.Host));
		await using ServiceProvider provider = services.BuildServiceProvider();

		SyslogText message = SyslogText.Parse(new SshSyslogMessageWriter(Options()).Write(item, link, sequenceId: 1));
		OptionsValidationException refused = await Assert.ThrowsAsync<OptionsValidationException>(async () =>
		{
			provider.GetService<IStartupValidator>()?.Validate();

			foreach (IHostedService service in provider.GetServices<IHostedService>())
			{
				await service.StartAsync(Token);
			}
		});

		Assert.Equal(["meta", "event@32473", "properties@32473", "chain@32473"], message.Elements.Select(static element => element.Id));
		Assert.All(message.Elements, static element => Assert.InRange(element.Id.Length, 1, 32));
		Assert.Equal("3", message["properties@32473"]["count"]);
		Assert.Contains(refused.Failures, static failure => failure.Contains(nameof(SshSyslogOptions.EnterpriseNumber), StringComparison.Ordinal));
		Assert.Throws<ArgumentException>(() => new SshSyslogExporter(unnumbered));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-021")]
	public void HostileUserName_StaysInsideItsValue()
	{
		const string USER = "a\"b\\c]d\n<13>1 forged";
		SshAuditEvent item = Event(userName: USER, type: SshAuditEventTypes.AUTHENTICATION);

		byte[] bytes = new SshSyslogMessageWriter(Options()).Write(item, chain: null, sequenceId: 1);

		SyslogText message = SyslogText.Parse(bytes);
		string text = Encoding.UTF8.GetString(bytes);
		Assert.Equal(SshPeerText.ForLog(USER), message["event@32473"]["user"]);
		Assert.Contains("a\\\"b\\\\", text, StringComparison.Ordinal);
		Assert.Contains("\\]d", text, StringComparison.Ordinal);
		Assert.Contains("<13>1 forged", message["event@32473"]["user"], StringComparison.Ordinal);
		Assert.DoesNotContain(bytes, static value => value < 0x20);
		Assert.Equal("uptime", message["event@32473"]["target"]);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-022")]
	public void Message_StartsWithTheByteOrderMarkAndIsUtf8()
	{
		byte[] body = Write(Event(userName: "Zo\u00eb")).Message;

		Assert.Equal([0xEF, 0xBB, 0xBF], body[..3]);
		string text = new UTF8Encoding(false, true).GetString(body.AsSpan(3));
		Assert.StartsWith("command ", text, StringComparison.Ordinal);
		Assert.Contains("user=Zo\u00eb", text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-023")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exporter disposes the transport it is given.")]
	public async Task LostMessage_LeavesAGapInTheSequenceIdentifier()
	{
		TransportDouble transport = new(static number => number == 2);
		await using SshSyslogExporter exporter = new(Options(), transport);

		for (int number = 0; number < 3; number++)
		{
			await exporter.WriteAsync(Event(), cancellationToken: Token);
		}

		SyslogText[] received = await transport.WaitAsync(2, Token);
		Assert.Equal(["1", "3"], received.Select(static message => message["meta"]["sequenceId"]));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-024")]
	public async Task Tls_ConnectsToPort6514AndFramesByOctetCount()
	{
		InMemoryCarrierConnector network = new();
		using X509Certificate2 certificate = TlsCollector.Certificate(_authority);
		await using SshSyslogExporter exporter = new(TlsCollector.Options(network, _authority));

		await exporter.WriteAsync(Event("first"), cancellationToken: Token);
		await exporter.WriteAsync(Event("Zo\u00eb"), cancellationToken: Token);
		await using InMemoryCarrier carrier = await network.AcceptAsync(Token);
		await using SslStream stream = await TlsCollector.AcceptAsync(carrier.Stream, certificate, SslProtocols.None, Token);
		byte[] first = Assert.IsType<byte[]>(await TlsCollector.ReadFrameAsync(stream, Token));
		byte[] second = Assert.IsType<byte[]>(await TlsCollector.ReadFrameAsync(stream, Token));

		Assert.Equal(TlsCollector.Address, carrier.LocalEndPoint);
		Assert.Equal("first", SyslogText.Parse(first)["event@32473"]["target"]);
		Assert.Equal("Zo\u00eb", SyslogText.Parse(second)["event@32473"]["target"]);
	}

	[Theory]
	[Trait("Case", "TC-AUDIT-025")]
	[InlineData("trusted", true)]
	[InlineData("fingerprint sha-1", true)]
	[InlineData("fingerprint sha-256", true)]
	[InlineData("expired", false)]
	[InlineData("unknown root", false)]
	public async Task CollectorCertificate_IsCheckedBeforeAnythingIsSent(string which, bool accepted)
	{
		using X509Certificate2 stranger = TlsCollector.Authority();
		using X509Certificate2 certificate = which switch
		{
			"trusted" => TlsCollector.Certificate(_authority),
			"expired" => TlsCollector.Certificate(_authority, lastDay: -1),
			"unknown root" => TlsCollector.Certificate(stranger),
			_ => TlsCollector.Certificate(authority: null),
		};
		InMemoryCarrierConnector network = new();
		SshSyslogOptions options = TlsCollector.Options(network, _authority);

		if (which.StartsWith("fingerprint ", StringComparison.Ordinal))
		{
			string label = which["fingerprint ".Length..];
			byte[] hash = certificate.GetCertHash(label == "sha-1" ? HashAlgorithmName.SHA1 : HashAlgorithmName.SHA256);
			options.CertificateFingerprints.Add($"{label}:{BitConverter.ToString(hash).Replace('-', ':')}");
		}

		await using SshSyslogTlsTransport transport = new(options);
		Task<byte[]> collected = CollectAsync();

		if (accepted)
		{
			await transport.SendAsync("<85>1 message"u8.ToArray(), Token);
			await transport.DisposeAsync();
			Assert.Equal("13 <85>1 message", Encoding.ASCII.GetString(await collected));
		}
		else
		{
			await Assert.ThrowsAsync<AuthenticationException>(async () => await transport.SendAsync("<85>1 message"u8.ToArray(), Token));
			Assert.Empty(await collected);
		}

		async Task<byte[]> CollectAsync()
		{
			await using InMemoryCarrier carrier = await network.AcceptAsync(Token);
			using MemoryStream plain = new();

			try
			{
				await using SslStream stream = await TlsCollector.AcceptAsync(carrier.Stream, certificate, SslProtocols.None, Token);
				await stream.CopyToAsync(plain, Token);
			}
			catch (Exception error) when (!accepted && error is IOException or AuthenticationException)
			{
				// The client ends the handshake when it refuses the certificate.
			}

			return plain.ToArray();
		}
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-026")]
	[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "Only up to TLS 1.2 an alert is a record type of its own on the wire.")]
	public async Task Stopping_SendsCloseNotifyBeforeTheConnectionCloses()
	{
		InMemoryCarrierConnector network = new();
		using X509Certificate2 certificate = TlsCollector.Certificate(_authority);
		await using SshSyslogTlsTransport transport = new(TlsCollector.Options(network, _authority));
		ValueTask sending = transport.SendAsync("message"u8.ToArray(), Token);
		await using InMemoryCarrier carrier = await network.AcceptAsync(Token);
		await using TappedCarrier tap = new(carrier);
		// In TLS 1.2 an alert is visible as a record of its own type.
		await using SslStream stream = await TlsCollector.AcceptAsync(tap.Stream, certificate, SslProtocols.Tls12, Token);
		await sending;
		Assert.Equal("message"u8.ToArray(), await TlsCollector.ReadFrameAsync(stream, Token));
		byte[] before = RecordTypes(tap.CopySeen());

		Task stopping = transport.DisposeAsync().AsTask();
		Assert.Null(await TlsCollector.ReadFrameAsync(stream, Token));
		// A receiver answers with its own close_notify (RFC 5425 section 4.4), which the sender waits for.
		await stream.ShutdownAsync();
		await stopping;
		byte[] rest = new byte[1];
		Assert.Equal(0, await tap.Stream.ReadAsync(rest, Token));

		const byte ALERT = 21;
		Assert.NotEmpty(before);
		Assert.DoesNotContain(ALERT, before);
		Assert.Equal(ALERT, RecordTypes(tap.CopySeen())[^1]);

		static byte[] RecordTypes(byte[] wire)
		{
			List<byte> types = [];

			for (int position = 0; position + 5 <= wire.Length; position += 5 + ((wire[position + 3] << 8) | wire[position + 4]))
			{
				types.Add(wire[position]);
			}

			return [.. types];
		}
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-027")]
	public void LongValue_IsShortenedToFitAndTheEventMarked()
	{
		string command = new('x', 100_000);

		byte[] bytes = new SshSyslogMessageWriter(Options()).Write(Event(command), chain: null, sequenceId: 1);

		SyslogText message = SyslogText.Parse(bytes);
		Assert.InRange(bytes.Length, 4096, 8192);
		Assert.Equal("true", message["event@32473"]["shortened"]);
		Assert.StartsWith(message["event@32473"]["target"], command, StringComparison.Ordinal);
		Assert.NotEmpty(message["event@32473"]["target"]);
		Assert.Equal("alice", message["event@32473"]["user"]);
		Assert.False(Write(Event()).Elements[1].Parameters.ContainsKey("shortened"));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-028")]
	public async Task Udp_PutsOneMessageOfAtMost1180OctetsIntoEachDatagram()
	{
		using UdpClient collector = new(new IPEndPoint(IPAddress.Loopback, 0));
		SshSyslogOptions options = Options();
		options.Host = "127.0.0.1";
		options.Port = ((IPEndPoint)collector.Client.LocalEndPoint!).Port;
		options.Transport = SshSyslogTransportKind.Udp;
		SshSyslogOptions defaults = Options();
		defaults.Transport = SshSyslogTransportKind.Udp;
		await using SshSyslogUdpTransport unsent = new(defaults);
		await using SshSyslogExporter exporter = new(options);

		await exporter.WriteAsync(Event("short"), cancellationToken: Token);
		await exporter.WriteAsync(Event(new string('y', 4000)), cancellationToken: Token);
		byte[] first = (await collector.ReceiveAsync(Token)).Buffer;
		byte[] second = (await collector.ReceiveAsync(Token)).Buffer;

		Assert.Equal(new DnsEndPoint(TlsCollector.Address.Host, 514), unsent.Target);
		Assert.Equal("short", SyslogText.Parse(first)["event@32473"]["target"]);
		Assert.Equal("true", SyslogText.Parse(second)["event@32473"]["shortened"]);
		Assert.InRange(second.Length, 1000, 1180);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-029")]
	public async Task HostAlone_UsesTls()
	{
		InMemoryCarrierConnector network = new();
		SshSyslogOptions options = new() { Host = TlsCollector.Address.Host, EnterpriseNumber = 32473, Connector = network };
		await using SshSyslogExporter exporter = new(options);

		await exporter.WriteAsync(Event(), cancellationToken: Token);
		await using InMemoryCarrier carrier = await network.AcceptAsync(Token);
		byte[] first = new byte[1];
		await carrier.Stream.ReadExactlyAsync(first, Token);

		Assert.Equal(SshSyslogTransportKind.Tls, new SshSyslogOptions().Transport);
		Assert.Equal(TlsCollector.Address, carrier.LocalEndPoint);
		// A TLS handshake record; a syslog message would start with '<'.
		Assert.Equal(22, first[0]);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-030")]
	public async Task TlsSettings_SetNoCipherSuitePolicy()
	{
		await using SshSyslogTlsTransport transport = new(Options());

		SslClientAuthenticationOptions settings = transport.CreateAuthenticationOptions();

		Assert.Equal(TlsCollector.Address.Host, settings.TargetHost);
		Assert.Null(settings.CipherSuitesPolicy);
		Assert.Equal(SslProtocols.None, settings.EnabledSslProtocols);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-031")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exporter disposes the transport it is given.")]
	public async Task CollectorOutage_SendsWhatWaitedInOrderAndReportsTheDropped()
	{
		SshSyslogOptions options = Options();
		options.QueueCapacity = 2;
		options.ReconnectDelay = TimeSpan.FromMilliseconds(10);
		TransportDouble transport = new();
		await using SshSyslogExporter exporter = new(options, transport);
		await exporter.WriteAsync(Event("before"), cancellationToken: Token);
		await transport.WaitAsync(1, Token);
		// The exporter frees the place in its queue only after the transport has returned.
		await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
		transport.Down = true;

		await exporter.WriteAsync(Event("during-1"), cancellationToken: Token);
		await exporter.WriteAsync(Event("during-2"), cancellationToken: Token);
		await Assert.ThrowsAsync<InvalidOperationException>(async () => await exporter.WriteAsync(Event("lost-1"), cancellationToken: Token));
		await Assert.ThrowsAsync<InvalidOperationException>(async () => await exporter.WriteAsync(Event("lost-2"), cancellationToken: Token));
		Assert.Equal(2, exporter.DroppedMessages);
		transport.Down = false;
		await transport.WaitAsync(4, Token);
		await exporter.WriteAsync(Event("after"), cancellationToken: Token);
		SyslogText[] received = await transport.WaitAsync(5, Token);

		Assert.Equal(["command", "command", "command", "events-lost", "command"], received.Select(static message => message.MessageId));
		Assert.Equal(
			["before", "during-1", "during-2", "after"],
			received.Where(static message => message.MessageId == "command").Select(static message => message["event@32473"]["target"]));
		Assert.Equal("2", received[3]["properties@32473"]["count"]);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-037")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exporter disposes the transport it is given.")]
	public async Task ExportedChain_ShowsWhereAMessageWasLost()
	{
		SshAuditChain chain = new();
		SshAuditRecord[] records = [.. Enumerable.Range(1, 5).Select(number => chain.Append(Event(number.ToString(CultureInfo.InvariantCulture))))];
		TransportDouble transport = new(static number => number == 3);
		await using SshSyslogExporter exporter = new(Options(), transport);

		foreach (SshAuditRecord record in records)
		{
			await exporter.WriteAsync(record.Event, record.Chain, Token);
		}

		SyslogText[] received = await transport.WaitAsync(4, Token);
		SshAuditChainPoint[] points =
		[
			.. received.Select(static message => message["chain@32473"]).Select(static link => new SshAuditChainPoint(
				long.Parse(link["sequence"], CultureInfo.InvariantCulture),
				Convert.FromBase64String(link["previous"]),
				Convert.FromBase64String(link["digest"]))),
		];
		SshAuditVerification result = SshAuditChainVerifier.VerifyLinks(points);

		Assert.Equal([1, 2, 4, 5], points.Select(static point => point.Sequence));
		Assert.All(points, point => Assert.Equal(records[point.Sequence - 1].Chain.Digest.ToArray(), point.Digest.ToArray()));
		Assert.Equal(new SshAuditVerification { Fault = SshAuditChainFault.NotLinked, Position = 3, Sequence = 4, LastIntactSequence = 2 }, result);
	}
}
