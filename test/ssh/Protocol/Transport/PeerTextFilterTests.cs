// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>What a filter of peer text changes in what the transport logs.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PeerTextFilterTests
{
	private const string CANARY = "canary-8c1d2e";
	private const int PEER_DISCONNECTED = 18005;
	private const int FILTER_FAILED = 18009;

	// The last two filters show that each gets what the one before it returned, and that the result is escaped.
	[Theory]
	[InlineData("none", "reason ByApplication: bye canary-8c1d2e")]
	[InlineData("drop", "reason ByApplication: ")]
	[InlineData("rewrite", "reason ByApplication: bye [removed]")]
	[InlineData("chain", "reason ByApplication: bye [removed]\\u000a")]
	[Trait("Case", "TC-LOGGING-002")]
	public async Task DisconnectDescription_IsLoggedAsTheFiltersLeaveIt(string kind, string expected)
	{
		Filter rewrite = new(static (_, text) => text.Replace(CANARY, "[removed]", StringComparison.Ordinal));
		IReadOnlyList<ISshPeerTextFilter> filters = kind switch
		{
			"drop" => [new Filter(static (_, _) => null), new Filter(static (_, _) => CANARY)],
			"rewrite" => [rewrite],
			"chain" => [rewrite, new Filter(static (_, text) => text + "\n")],
			_ => [],
		};

		(Entries log, SshDisconnectedException end) = await DisconnectAsync(filters, TestContext.Current.CancellationToken);

		(int _, string text) = Assert.Single(log.All, static entry => entry.Id == PEER_DISCONNECTED);
		Assert.EndsWith(expected, text, StringComparison.Ordinal);
		Assert.Equal(SshDisconnectReason.ByApplication, end.DisconnectReason);
		// The caller still gets what the peer said.
		Assert.Equal($"bye {CANARY}", end.Disconnect?.Description);
	}

	[Fact]
	[Trait("Case", "TC-LOGGING-003")]
	public async Task FilterThatThrows_LogsNoTextOfThePeer_AndTheConnectionGoesOn()
	{
		Filter failing = new(static (_, text) => throw new InvalidOperationException(text));

		(Entries log, SshDisconnectedException end) = await DisconnectAsync([failing], TestContext.Current.CancellationToken);

		Assert.Equal(SshDisconnectReason.ByApplication, end.DisconnectReason);
		Assert.Contains(log.All, static entry => entry.Id == PEER_DISCONNECTED);
		// Said once, however often it fails.
		(int _, string warning) = Assert.Single(log.All, static entry => entry.Id == FILTER_FAILED);
		Assert.Contains(nameof(InvalidOperationException), warning, StringComparison.Ordinal);
		Assert.All(log.All, static entry => Assert.DoesNotContain(CANARY, entry.Text, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-LOGGING-004")]
	public async Task SoftwareVersionServiceNameAndDebugText_AreFiltered()
	{
		await using PeerSession session = new();
		Entries log = new();
		ConcurrentQueue<(SshPeerTextKind Kind, string Text)> asked = new();
		ConcurrentQueue<SshDebugMessage> debug = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Logger = log;
		options.DebugListener = debug.Enqueue;
		options.PeerTextFilters =
		[
			new Filter((kind, text) =>
			{
				asked.Enqueue((kind, text));

				return "[removed]";
			}),
		];
		await using SshTransport transport = await session.ConnectServerAsync(options);
		ValueTask<string> accepted = transport.AcceptServiceAsync(session.Token);

		await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.DEBUG).WriteByte(1).WriteString(CANARY).WriteString("").ToArray());
		await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.SERVICE_REQUEST).WriteString(CANARY).ToArray());
		await session.ExpectDisconnectAsync(SshDisconnectReason.ServiceNotAvailable);
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await accepted);

		Assert.Equal(
			[SshPeerTextKind.SoftwareVersion, SshPeerTextKind.DebugMessage, SshPeerTextKind.ServiceName],
			asked.Select(static item => item.Kind));
		SshDebugMessage message = Assert.Single(debug);
		Assert.Equal("[removed]", message.LogText);
		Assert.Equal(CANARY, message.TerminalText);
		Assert.All(log.All, static entry => Assert.DoesNotContain(CANARY, entry.Text, StringComparison.Ordinal));
		Assert.Equal(2, log.All.Count(static entry => entry.Text.Contains("[removed]", StringComparison.Ordinal)));
	}

	private static async Task<(Entries Log, SshDisconnectedException End)> DisconnectAsync(IReadOnlyList<ISshPeerTextFilter> filters, CancellationToken cancellationToken = default)
	{
		await using PeerSession session = new();
		Entries log = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Logger = log;
		options.PeerTextFilters = filters;
		await using SshTransport transport = await session.ConnectServerAsync(options);

		await session.SendAsync(new PeerDataWriter()
			.WriteByte(SshMessageNumbers.DISCONNECT)
			.WriteUInt32((uint)SshDisconnectReason.ByApplication)
			.WriteString($"bye {CANARY}")
			.WriteString("")
			.ToArray());
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(session.Token, cancellationToken);
		SshDisconnectedException end = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await transport.ReceiveAsync(linked.Token));

		return (log, end);
	}

	private sealed class Filter(Func<SshPeerTextKind, string, string?> filter) : ISshPeerTextFilter
	{
		string? ISshPeerTextFilter.Filter(SshPeerTextKind kind, string text) => filter(kind, text);
	}

	private sealed class Entries : ILogger
	{
		private readonly ConcurrentQueue<(int Id, string Text)> _entries = new();

		public IReadOnlyCollection<(int Id, string Text)> All => _entries;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
			_entries.Enqueue((eventId.Id, $"{formatter(state, exception)}{exception}"));
	}
}
