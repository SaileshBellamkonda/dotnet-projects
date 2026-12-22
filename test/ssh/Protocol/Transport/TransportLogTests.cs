// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>What the transport logs and traces (RFC 4251 section 9.3, RFC 5424 section 8.2).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportLogTests
{
	private const string CANARY = "canary-5f3a9c";
	private const string NONE = "none";

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-LOGGING-001")]
	public async Task NoMac_IsWarnedAbout(bool none)
	{
		await using PeerSession session = new();
		Entries log = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.Ciphers.Replace(new PlainCipher(TestRegistry.CIPHER) { MacMode = SshCipherMacMode.Separate });
		options.Registry.Macs.Add(new NoMac());
		options.Logger = log;
		PeerKexInit init = none ? new() { MacClientToServer = [NONE], MacServerToClient = [NONE] } : new();

		await using SshTransport transport = await session.ConnectServerAsync(options, init);

		Assert.NotEmpty(log.All);
		Assert.Equal(none, log.All.Any(static entry => entry.Level == LogLevel.Warning && entry.Text.Contains("tamper", StringComparison.Ordinal)));
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-003")]
	public async Task NoSecret_ReachesTheLogOrASpan()
	{
		await using PeerSession session = new();
		Entries log = new();
		using Activity root = new("test");
		root.Start();
		using Spans spans = new(root);
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.Logger = log;
		await using (SshTransport transport = await session.ConnectClientAsync(options))
		{
			byte[] secret = Encoding.UTF8.GetBytes(CANARY);
			await transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_REQUEST, secret), session.Token);
			await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, secret), session.Token);
			await session.ExpectAsync(SshMessageNumbers.USERAUTH_REQUEST);
			await session.ExpectAsync(SshMessageNumbers.CHANNEL_DATA);
			await session.RekeyAsync(sutIsServer: false);
			await session.SendAsync([SshMessageNumbers.CHANNEL_DATA, .. secret]);
			await transport.ReceiveAsync(session.Token);
		}

		string written = string.Join('\n', log.All.Select(static entry => entry.Text).Concat(spans.Text));

		Assert.NotEmpty(log.All);
		Assert.NotEmpty(spans.Text);

		foreach (string form in (string[])[CANARY, Convert.ToHexString(Encoding.UTF8.GetBytes(CANARY)), Convert.ToBase64String(Encoding.UTF8.GetBytes(CANARY))])
		{
			Assert.DoesNotContain(form, written, StringComparison.OrdinalIgnoreCase);
		}
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-005")]
	public async Task PeerText_IsEscapedInEveryRecord()
	{
		await using PeerSession session = new();
		Entries log = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Logger = log;
		await using SshTransport transport = await session.ConnectServerAsync(options);

		await session.SendAsync(new PeerDataWriter()
			.WriteByte(SshMessageNumbers.DISCONNECT)
			.WriteUInt32((uint)SshDisconnectReason.ByApplication)
			.WriteString("bye\u001b[2J\r\nforged record\u009b")
			.WriteString("")
			.ToArray());
		await transport.Closed.WaitAsync(session.Token);

		Assert.Contains(log.All, static entry => entry.Text.Contains("\\u001b[2J\\u000d\\u000aforged record\\u009b", StringComparison.Ordinal));
		Assert.All(log.All, static entry => Assert.DoesNotContain(entry.Text, char.IsControl));
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-001")]
	public async Task HandshakeAndRekey_AreTraced()
	{
		await using PeerSession session = new();
		using Activity root = new("test");
		root.Start();
		using Spans spans = new(root);
		await using SshTransport transport = await session.ConnectServerAsync();
		await session.RekeyAsync(sutIsServer: true);

		// Delivered only after the exchange is over, so both spans have stopped.
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		await transport.ReceiveAsync(session.Token);

		Assert.Equal(["ssh.handshake", "ssh.rekey"], spans.Stopped.Select(static span => span.OperationName));
		Assert.All(spans.Stopped, static span => Assert.Equal(TestRegistry.KEY_EXCHANGE, span.GetTagItem("ssh.kex.algorithm")));
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-049")]
	public async Task RefusedService_IsLogged_WithItsNameCutShort()
	{
		await using PeerSession session = new();
		Entries log = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Logger = log;
		await using SshTransport transport = await session.ConnectServerAsync(options);
		ValueTask<string> accepted = transport.AcceptServiceAsync(session.Token);
		string name = new('s', 5000);

		await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.SERVICE_REQUEST).WriteString(name).ToArray());

		await session.ExpectDisconnectAsync(SshDisconnectReason.ServiceNotAvailable);
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await accepted);
		Assert.Contains(log.All, static entry => entry.Text.Contains("sss", StringComparison.Ordinal));
		Assert.All(log.All, static entry => Assert.True(entry.Text.Length < 300));
	}

	private sealed class Entries : ILogger
	{
		private readonly ConcurrentQueue<(LogLevel Level, string Text)> _entries = new();

		public IReadOnlyCollection<(LogLevel Level, string Text)> All => _entries;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
			_entries.Enqueue((logLevel, $"{formatter(state, exception)}{exception}"));
	}

	/// <summary>Collects the spans of the transport that belong to one test.</summary>
	private sealed class Spans : IDisposable
	{
		private readonly ConcurrentQueue<Activity> _stopped = new();
		private readonly ActivityListener _listener;

		public Spans(Activity root)
		{
			_listener = new ActivityListener
			{
				ShouldListenTo = static source => source.Name == "GoldBull.Ssh.Protocol",
				Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
				ActivityStopped = activity =>
				{
					if (activity.TraceId == root.TraceId)
					{
						_stopped.Enqueue(activity);
					}
				},
			};
			ActivitySource.AddActivityListener(_listener);
		}

		public IReadOnlyCollection<Activity> Stopped => _stopped;

		public IEnumerable<string> Text => _stopped.Select(static span =>
			$"{span.DisplayName} {span.StatusDescription} {string.Join(' ', span.TagObjects.Select(static tag => $"{tag.Key}={tag.Value}"))} {string.Join(' ', span.Events.Select(static item => item.Name))}");

		public void Dispose() => _listener.Dispose();
	}

	private sealed class NoMac : ISshMacAlgorithm
	{
		public string Name => NONE;

		public int KeyLength => 0;

		public int TagLength => 0;

		public bool EncryptThenMac => false;

		public ISshMac Create(ReadOnlySpan<byte> key) => new NoProtection();
	}

	private sealed class NoProtection : ISshMac
	{
		public void Compute(uint sequenceNumber, ReadOnlySpan<byte> packet, Span<byte> tag)
		{
		}

		public bool Verify(uint sequenceNumber, ReadOnlySpan<byte> packet, ReadOnlySpan<byte> tag) => true;

		public void Dispose()
		{
		}
	}
}
