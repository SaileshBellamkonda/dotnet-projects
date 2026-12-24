// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 5424 section 6; RFC 5425 section 4.3.

using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using GoldBull.Ssh.Audit.Syslog.Tests.Doubles;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Server.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Audit.Syslog.Tests;

// What a peer or a plug-in puts into an event, the limits of a message, and the life of an exporter.
public sealed partial class SyslogTests
{
	// Ends a value, an element and a line, and begins a message of its own, if anything of it were taken as written.
	private const string HOSTILE = "x\"] [fake@1 a=\"b\"\r\n<13>1 y\\";

	[Fact]
	[Trait("Case", "TC-AUDIT-021")]
	public void HostileTextInEveryField_AddsNoElementParameterOrLine()
	{
		SshAuditEvent item = new()
		{
			Type = HOSTILE,
			Time = DateTimeOffset.UnixEpoch,
			Outcome = SshAuditOutcome.Success,
			ConnectionId = HOSTILE,
			UserName = HOSTILE,
			Method = HOSTILE,
			KeyFingerprint = HOSTILE,
			Action = HOSTILE,
			Target = HOSTILE,
			Algorithms = new SshNegotiatedAlgorithms
			{
				KeyExchange = HOSTILE,
				HostKey = HOSTILE,
				CipherClientToServer = HOSTILE,
				CipherServerToClient = HOSTILE,
				MacClientToServer = HOSTILE,
				MacServerToClient = HOSTILE,
				CompressionClientToServer = HOSTILE,
				CompressionServerToClient = HOSTILE,
			},
			Properties = new Dictionary<string, string> { [HOSTILE] = HOSTILE, [string.Empty] = HOSTILE, ["a=b c]d\"e"] = HOSTILE },
		};

		byte[] bytes = new SshSyslogMessageWriter(Options()).Write(item, chain: null, sequenceId: 1);
		SyslogText message = SyslogText.Parse(bytes);

		Assert.DoesNotContain(bytes, static value => value < 0x20);
		Assert.Equal(["meta", "event@32473", "properties@32473"], message.Elements.Select(static element => element.Id));
		Assert.Equal(
			[
				"outcome", "connection", "user", "method", "fingerprint", "action", "target", "kex", "host-key", "cipher-c2s",
				"cipher-s2c", "mac-c2s", "mac-s2c", "compression-c2s", "compression-s2c",
			],
			message["event@32473"].Keys);
		Assert.All(message["event@32473"].Skip(1), static parameter => Assert.Equal(SshPeerText.ForLog(HOSTILE), parameter.Value));
		Assert.Equal(3, message["properties@32473"].Count);
		Assert.All(message["properties@32473"], static property =>
		{
			Assert.InRange(property.Key.Length, 1, 32);
			Assert.DoesNotContain(property.Key, static letter => letter is '=' or ' ' or ']' or '"' or < '!' or > '~');
			Assert.Equal(SshPeerText.ForLog(HOSTILE), property.Value);
		});
		Assert.DoesNotContain(message.MessageId, static letter => letter is < '!' or > '~');
		Assert.InRange(message.MessageId.Length, 1, 32);
	}

	// Each limit falls somewhere else in the value, so that one of them would split a character or an escape.
	[Theory]
	[Trait("Case", "TC-AUDIT-027")]
	[InlineData("\u00e9")]
	[InlineData("\u20ac")]
	[InlineData("\U0001f600")]
	[InlineData("\"")]
	[InlineData("\\")]
	[InlineData("\n")]
	[InlineData("]")]
	public void ShortenedValue_SplitsNoCharacterAndNoEscape(string unit)
	{
		string value = string.Concat(Enumerable.Repeat(unit, 3000));

		for (int limit = 1180; limit < 1192; limit++)
		{
			SshSyslogOptions options = Options();
			options.MaximumMessageLength = limit;

			byte[] bytes = new SshSyslogMessageWriter(options).Write(Event(value, value), chain: null, sequenceId: 1);

			SyslogText message = SyslogText.Parse(bytes);
			Assert.InRange(bytes.Length, limit - 40, limit);
			Assert.Equal("true", message["event@32473"]["shortened"]);
			Assert.StartsWith(message["event@32473"]["target"], SshPeerText.ForLog(value), StringComparison.Ordinal);
			Assert.StartsWith(message["event@32473"]["user"], SshPeerText.ForLog(value), StringComparison.Ordinal);
			_ = new UTF8Encoding(false, true).GetString(message.Message);
		}
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-027")]
	public void PropertiesThatCannotFit_AreLeftOutAndTheEventMarked()
	{
		SshAuditEvent item = Event() with
		{
			Properties = Enumerable.Range(0, 2000).ToDictionary(static number => $"name-{number:D25}", static _ => "value"),
		};

		byte[] bytes = new SshSyslogMessageWriter(Options()).Write(item, chain: null, sequenceId: 1);

		SyslogText message = SyslogText.Parse(bytes);
		Assert.InRange(bytes.Length, 1, 8192);
		Assert.Equal(["meta", "event@32473"], message.Elements.Select(static element => element.Id));
		Assert.Equal("true", message["event@32473"]["shortened"]);
		Assert.Equal("uptime", message["event@32473"]["target"]);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-017")]
	public void Facility_IsPartOfThePriority()
	{
		SshSyslogOptions options = Options();
		options.Facility = 4;

		Assert.Equal("<38>1", Write(Event(outcome: SshAuditOutcome.Success), options).PriorityAndVersion);

		foreach (int facility in new[] { -1, 24 })
		{
			options.Facility = facility;
			Assert.Throws<ArgumentException>(() => new SshSyslogMessageWriter(options));
		}
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-027")]
	public void LengthTooShortForTheFixedFields_IsRefused()
	{
		SshSyslogOptions options = Options();
		options.MaximumMessageLength = 1023;

		Assert.Throws<ArgumentException>(() => new SshSyslogMessageWriter(options));
	}

	[Theory]
	[Trait("Case", "TC-AUDIT-031")]
	[InlineData(0, 1000)]
	[InlineData(1, 0)]
	public void QueueThatHoldsNothingAndRetryWithoutAPause_AreRefused(int capacity, int delayMilliseconds)
	{
		SshSyslogOptions options = Options();
		options.QueueCapacity = capacity;
		options.ReconnectDelay = TimeSpan.FromMilliseconds(delayMilliseconds);

		Assert.Throws<ArgumentException>(() => new SshSyslogExporter(options));
	}

	[Theory]
	[Trait("Case", "TC-AUDIT-025")]
	[InlineData("md5:00:11")]
	[InlineData("sha-1:00:11")]
	[InlineData("sha-256")]
	[InlineData("sha-1:ZZ:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00")]
	public void FingerprintOfAnotherForm_IsRefused(string fingerprint)
	{
		SshSyslogOptions options = Options();
		options.CertificateFingerprints.Add(fingerprint);

		Assert.Throws<ArgumentException>(() => new SshSyslogTlsTransport(options));
	}

	[Theory]
	[Trait("Case", "TC-AUDIT-024")]
	[InlineData("", null)]
	[InlineData("collector.example", 0)]
	[InlineData("collector.example", 65536)]
	public void CollectorThatCannotBeReached_IsRefused(string host, int? port)
	{
		SshSyslogOptions options = Options();
		options.Host = host;
		options.Port = port;

		Assert.Throws<ArgumentException>(() => new SshSyslogExporter(options));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-028")]
	public void DatagramLongerThanUdpCarries_IsRefused()
	{
		SshSyslogOptions options = Options();
		options.Transport = SshSyslogTransportKind.Udp;
		options.MaximumMessageLength = 65_508;

		Assert.Throws<ArgumentException>(() => new SshSyslogUdpTransport(options));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-031")]
	public async Task CollectorThatClosesTheConnection_IsConnectedToAgain()
	{
		InMemoryCarrierConnector network = new();
		using X509Certificate2 certificate = TlsCollector.Certificate(_authority);
		SshSyslogOptions options = TlsCollector.Options(network, _authority);
		options.ReconnectDelay = TimeSpan.FromMilliseconds(10);
		await using SshSyslogExporter exporter = new(options);
		await exporter.WriteAsync(Event("first"), cancellationToken: Token);

		await using (InMemoryCarrier carrier = await network.AcceptAsync(Token))
		{
			await using SslStream stream = await TlsCollector.AcceptAsync(carrier.Stream, certificate, SslProtocols.None, Token);
			Assert.NotNull(await TlsCollector.ReadFrameAsync(stream, Token));
			await stream.ShutdownAsync();
		}

		// The exporter is given the time to see the end, which nothing tells a test.
		await Task.Delay(TimeSpan.FromMilliseconds(200), Token);
		await exporter.WriteAsync(Event("second"), cancellationToken: Token);
		await using InMemoryCarrier next = await network.AcceptAsync(Token);
		await using SslStream again = await TlsCollector.AcceptAsync(next.Stream, certificate, SslProtocols.None, Token);

		byte[] second = Assert.IsType<byte[]>(await TlsCollector.ReadFrameAsync(again, Token));
		Assert.Equal("second", SyslogText.Parse(second)["event@32473"]["target"]);
		Assert.Equal("2", SyslogText.Parse(second)["meta"]["sequenceId"]);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-031")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exporter disposes the transport it is given.")]
	public async Task CollectorThatCannotBeReached_IsLoggedOncePerOutage()
	{
		SshSyslogOptions options = Options();
		options.ReconnectDelay = TimeSpan.FromMilliseconds(5);
		using LogDouble log = new();
		TransportDouble transport = new() { Down = true };
		await using SshSyslogExporter exporter = new(options, transport, log);
		await exporter.WriteAsync(Event("first"), cancellationToken: Token);
		await exporter.WriteAsync(Event("second"), cancellationToken: Token);
		await RefusedAsync(transport, 5);

		(int id, string text) = Assert.Single(log.Records);
		Assert.Equal(17602, id);
		Assert.Contains(nameof(IOException), text, StringComparison.Ordinal);
		Assert.DoesNotContain("The collector is gone.", text, StringComparison.Ordinal);

		transport.Down = false;
		await transport.WaitAsync(2, Token);
		transport.Down = true;
		await exporter.WriteAsync(Event("third"), cancellationToken: Token);
		await RefusedAsync(transport, transport.Refused + 5);

		Assert.Equal([17602, 17602], log.Records.Select(static record => record.Id));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-031")]
	public async Task ExportAddedToAHost_LogsWithTheLoggerOfTheHost()
	{
		using LogDouble log = new();
		ServiceCollection services = new();
		services.AddSingleton<ILoggerFactory>(log);
		services.AddSsh().ConfigureGovernance(static governance => governance.AddSyslogExport("tests", static options =>
		{
			options.Host = TlsCollector.Address.Host;
			options.EnterpriseNumber = 32473;
			options.Connector = new NoRoute();
		}));
		await using ServiceProvider provider = services.BuildServiceProvider();

		ISshAuditRecorder recorder = Assert.IsType<ISshAuditRecorder>(provider.GetSshAuditRecorder(), exactMatch: false);
		Assert.True(await recorder.RecordAsync(Event(), Token));

		while (log.Records.All(static record => record.Id != 17602))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}
	}

	// A closed port answers with an ICMP message, which says nothing about later datagrams and must not fail them.
	[Fact]
	[Trait("Case", "TC-AUDIT-031")]
	public async Task UdpCollectorThatIsNotThere_FailsNoSend()
	{
		SshSyslogOptions options = Options();
		options.Host = "127.0.0.1";
		options.Transport = SshSyslogTransportKind.Udp;

		using (UdpClient closed = new(new IPEndPoint(IPAddress.Loopback, 0)))
		{
			options.Port = ((IPEndPoint)closed.Client.LocalEndPoint!).Port;
		}

		await using SshSyslogUdpTransport transport = new(options);

		for (int number = 0; number < 6; number++)
		{
			await transport.SendAsync("message"u8.ToArray(), Token);
			await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
		}
	}

	private async Task RefusedAsync(TransportDouble transport, int count)
	{
		while (transport.Refused < count)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(5), Token);
		}
	}

	// In TLS 1.3 a collector still writes after the client has finished the handshake and may have sent all it has.
	[Fact]
	[Trait("Case", "TC-AUDIT-026")]
	[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "The order of the writes this needs is that of TLS 1.3.")]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The handshake is awaited before the end of the scope.")]
	public async Task StoppingRightAfterASend_LetsTheCollectorFinishAndReceive()
	{
		InMemoryCarrierConnector network = new();
		using X509Certificate2 certificate = TlsCollector.Certificate(_authority);
		await using SshSyslogTlsTransport transport = new(TlsCollector.Options(network, _authority));
		Task sending = transport.SendAsync("message"u8.ToArray(), Token).AsTask();
		await using InMemoryCarrier carrier = await network.AcceptAsync(Token);
		await using SlowCollectorStream slow = new(carrier.Stream);
		Task<SslStream> accepting = TlsCollector.AcceptAsync(slow, certificate, SslProtocols.Tls13, Token);
		await sending;

		Task stopping = transport.DisposeAsync().AsTask();

		// Long enough for a transport that does not wait for the collector to have closed.
		await Task.WhenAny(stopping, Task.Delay(TimeSpan.FromMilliseconds(100), Token));
		slow.Release();
		await using SslStream stream = await accepting;

		Assert.Equal("message"u8.ToArray(), await TlsCollector.ReadFrameAsync(stream, Token));
		Assert.Null(await TlsCollector.ReadFrameAsync(stream, Token));
		await AnswerCloseAsync(stream);
		await stopping;
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-026")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exporter disposes the transport it is given.")]
	public async Task Stopping_SendsWhatWaitsAndTakesNothingMore()
	{
		TransportDouble transport = new();
		SshSyslogExporter exporter = new(Options(), transport);

		for (int number = 0; number < 200; number++)
		{
			await exporter.WriteAsync(Event(), cancellationToken: Token);
		}

		await exporter.DisposeAsync();
		await exporter.DisposeAsync();

		Assert.Equal(200, transport.Received.Count);
		await Assert.ThrowsAsync<ObjectDisposedException>(async () => await exporter.WriteAsync(Event(), cancellationToken: Token));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-026")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exporter disposes the transport it is given.")]
	public async Task StoppingWhileTheCollectorIsGone_DoesNotWaitForIt()
	{
		SshSyslogOptions options = Options();
		options.ReconnectDelay = TimeSpan.FromHours(1);
		SshSyslogExporter exporter = new(options, new TransportDouble { Down = true });
		await exporter.WriteAsync(Event(), cancellationToken: Token);
		long started = Stopwatch.GetTimestamp();

		await exporter.DisposeAsync();

		Assert.InRange(Stopwatch.GetElapsedTime(started), TimeSpan.Zero, TimeSpan.FromSeconds(10));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-040")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exporter disposes the transport it is given.")]
	public async Task StoppingWithMessagesStillQueued_CountsThemAndLogsOneWarning()
	{
		SshSyslogOptions options = Options();
		options.QueueCapacity = 3;
		options.ReconnectDelay = TimeSpan.FromHours(1);
		using LogDouble log = new();
		SshSyslogExporter exporter = new(options, new TransportDouble { Down = true }, log);

		for (int number = 0; number < 3; number++)
		{
			await exporter.WriteAsync(Event("secret-target"), cancellationToken: Token);
		}

		// One more than the queue holds.
		await Assert.ThrowsAsync<InvalidOperationException>(async () => await exporter.WriteAsync(Event(), cancellationToken: Token));
		await exporter.DisposeAsync();

		Assert.Equal(4, exporter.DroppedMessages);
		(int _, string text) = Assert.Single(log.Records, static record => record.Id == 17604);
		Assert.Contains(" 4 ", text, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-target", text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-040")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exporter disposes the transport it is given.")]
	public async Task StoppingWithEverythingSent_LogsNothing()
	{
		using LogDouble log = new();
		SshSyslogExporter exporter = new(Options(), new TransportDouble(), log);
		await exporter.WriteAsync(Event(), cancellationToken: Token);

		await exporter.DisposeAsync();

		Assert.Equal(0, exporter.DroppedMessages);
		Assert.Empty(log.Records);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-024")]
	public async Task ExportAddedToAServer_ReceivesItsEventsUntilItIsRemoved()
	{
		InMemoryCarrierConnector network = new();
		using X509Certificate2 certificate = TlsCollector.Certificate(_authority);
		ServiceCollection services = new();
		services.AddSshServer().ConfigureGovernance(governance => governance.AddSyslogExport("tests", options =>
		{
			options.Host = TlsCollector.Address.Host;
			options.EnterpriseNumber = 32473;
			options.Connector = network;
			options.RevocationMode = X509RevocationMode.NoCheck;
			options.TrustedRoots.Add(_authority);
		}));
		ServiceCollection removed = new();
		removed.AddSshServer().ConfigureGovernance(static governance =>
		{
			governance.AddSyslogExport("tests", static options => options.Host = TlsCollector.Address.Host);
			governance.RemoveAuditSink("tests", SshSyslogExporter.SINK_NAME);
		});
		await using ServiceProvider provider = services.BuildServiceProvider();
		await using ServiceProvider without = removed.BuildServiceProvider();

		ISshAuditRecorder recorder = Assert.IsType<ISshAuditRecorder>(provider.GetSshAuditRecorder(), exactMatch: false);
		Assert.True(await recorder.RecordAsync(Event("wired"), Token));
		await using InMemoryCarrier carrier = await network.AcceptAsync(Token);
		await using SslStream stream = await TlsCollector.AcceptAsync(carrier.Stream, certificate, SslProtocols.None, Token);

		byte[] frame = Assert.IsType<byte[]>(await TlsCollector.ReadFrameAsync(stream, Token));
		Assert.Equal("wired", SyslogText.Parse(frame)["event@32473"]["target"]);
		Assert.Null(without.GetSshAuditRecorder());

		// The container made the exporter, so it is the container that ends it.
		Task stopping = provider.DisposeAsync().AsTask();
		Assert.Null(await TlsCollector.ReadFrameAsync(stream, Token));
		await AnswerCloseAsync(stream);
		await stopping;
	}

	// The collector's close_notify. The exporter waits for it for a bounded time only, so a busy test host can find the
	// link closed already (RFC 5425 section 4.4 lets the sender close).
	private static async Task AnswerCloseAsync(SslStream stream)
	{
		try
		{
			await stream.ShutdownAsync();
		}
		catch (IOException)
		{
		}
	}

	// Everything that is not shortened at its longest, and every value too long.
	[Fact]
	[Trait("Case", "TC-AUDIT-027")]
	public void ShortestLimit_HoldsTheLargestFixedParts()
	{
		string huge = new('x', 5000);
		SshAuditEvent item = new()
		{
			Type = huge,
			Sequence = long.MaxValue,
			Time = DateTimeOffset.MaxValue,
			Outcome = SshAuditOutcome.Success,
			ConnectionId = huge,
			UserName = huge,
			RemoteEndPoint = new IPEndPoint(IPAddress.IPv6Loopback, 65535),
			LocalEndPoint = new IPEndPoint(IPAddress.IPv6Loopback, 65535),
			Method = huge,
			KeyFingerprint = huge,
			Action = huge,
			Target = huge,
			DisconnectReason = SshDisconnectReason.ByApplication,
			Algorithms = new SshNegotiatedAlgorithms
			{
				KeyExchange = huge,
				HostKey = huge,
				CipherClientToServer = huge,
				CipherServerToClient = huge,
				MacClientToServer = huge,
				MacServerToClient = huge,
				CompressionClientToServer = huge,
				CompressionServerToClient = huge,
			},
			Properties = new Dictionary<string, string> { [huge] = huge },
		};
		SshSyslogOptions options = Options();
		options.MaximumMessageLength = 1024;
		options.Facility = 23;
		options.EnterpriseNumber = int.MaxValue;
		options.HostName = huge;
		options.ApplicationName = huge;
		options.ProcessId = huge;
		SshAuditChainLink link = new() { PreviousDigest = new byte[32], Digest = new byte[32] };

		byte[] bytes = new SshSyslogMessageWriter(options).Write(item, link, sequenceId: int.MaxValue);

		Assert.InRange(bytes.Length, 1, 1024);
		Assert.Contains(SyslogText.Parse(bytes).Elements, static element => element.Id.StartsWith("chain@", StringComparison.Ordinal));
	}

	// A trusted chain to a certificate for another name is not the collector.
	[Fact]
	[Trait("Case", "TC-AUDIT-025")]
	public async Task CertificateForAnotherName_IsRefused()
	{
		InMemoryCarrierConnector network = new();
		using X509Certificate2 certificate = TlsCollector.Certificate(_authority);
		SshSyslogOptions options = TlsCollector.Options(network, _authority);
		options.Host = "other.example";
		await using SshSyslogTlsTransport transport = new(options);
		Task sending = transport.SendAsync("message"u8.ToArray(), Token).AsTask();

		await using InMemoryCarrier carrier = await network.AcceptAsync(Token);

		try
		{
			await using SslStream stream = await TlsCollector.AcceptAsync(carrier.Stream, certificate, SslProtocols.None, Token);
		}
		catch (Exception error) when (error is IOException or AuthenticationException)
		{
			// The client ends the handshake.
		}

		await Assert.ThrowsAsync<AuthenticationException>(() => sending);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-024")]
	public async Task ClientCertificate_IsShownToACollectorThatAsks()
	{
		InMemoryCarrierConnector network = new();
		using X509Certificate2 certificate = TlsCollector.Certificate(_authority);
		using X509Certificate2 own = TlsCollector.ClientCertificate();
		SshSyslogOptions options = TlsCollector.Options(network, _authority);
		options.ClientCertificate = own;
		await using SshSyslogTlsTransport transport = new(options);
		Task sending = transport.SendAsync("message"u8.ToArray(), Token).AsTask();
		await using InMemoryCarrier carrier = await network.AcceptAsync(Token);
		await using SslStream stream = new(carrier.Stream, leaveInnerStreamOpen: true);
		string? shown = null;

		await stream.AuthenticateAsServerAsync(
			new SslServerAuthenticationOptions
			{
				ServerCertificate = certificate,
				ClientCertificateRequired = true,
				RemoteCertificateValidationCallback = (_, presented, _, _) =>
				{
					shown = (presented as X509Certificate2)?.Thumbprint;

					return shown == own.Thumbprint;
				},
			},
			Token);
		await sending;

		Assert.Equal(own.Thumbprint, shown);
	}
}
