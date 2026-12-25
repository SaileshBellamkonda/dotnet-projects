// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;
using GoldBull.Ssh.TestKit.Time;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>Checking that a quiet peer is still there (RFC 4254 section 4).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KeepaliveTests : IDisposable
{
	private const string MARKER = "marker@goldbull.test";

	private static readonly TimeSpan _interval = TimeSpan.FromSeconds(10);

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ManualTimeProvider _time = new();

	public KeepaliveTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CLIENT-018")]
	public async Task QuietConnection_IsAsked_AndAFailureReplyCountsAsAlive()
	{
		await using WireServer server = new();
		Task serving = server.ServeAsync(Token);
		await using TestClient client = NewClient(server, _interval);
		await using ISshConnection connection = await ConnectAsync(client);

		for (int sent = 0; sent < 5; sent++)
		{
			_time.Advance(_interval);
			(string name, bool wantReply) = await server.NextRequestAsync(Token);
			Assert.NotEqual(MARKER, name);
			Assert.True(wantReply);
		}

		Assert.False(connection.Closed.IsCompleted);
		Assert.False(serving.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-019")]
	public async Task Traffic_PostponesTheKeepalive()
	{
		await using WireServer server = new();
		Task serving = server.ServeAsync(Token);
		await using TestClient client = NewClient(server, _interval);
		await using ISshConnection connection = await ConnectAsync(client);

		for (int round = 0; round < 4; round++)
		{
			_time.Advance(_interval / 2);
			await connection.SendGlobalRequestAsync(Marker(), Token);
			Assert.Equal(MARKER, (await server.NextRequestAsync(Token)).Name);
		}

		Assert.False(serving.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-020")]
	public async Task SilentPeer_FailsTheConnection_AndPendingCalls()
	{
		await using WireServer server = new() { Silent = true };
		Task serving = server.ServeAsync(Token);
		using RecordingLoggerFactory log = new();
		await using TestClient client = NewClient(server, _interval, log);
		await using ISshConnection connection = await ConnectAsync(client);
		Task<SshRequestReply> pending = connection.SendGlobalRequestAsync(Marker(), Token).AsTask();
		Assert.Equal(MARKER, (await server.NextRequestAsync(Token)).Name);

		for (int interval = 0; interval < 5 && !connection.Closed.IsCompleted; interval++)
		{
			_time.Advance(_interval);
			await Task.WhenAny(server.NextRequestAsync(Token).AsTask(), connection.Closed).WaitAsync(Token);
		}

		await connection.Closed.WaitAsync(Token);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => pending.WaitAsync(Token));
		Assert.False(serving.IsCompletedSuccessfully);
		Assert.Contains(log.Entries, static entry => entry.Level == LogLevel.Warning && entry.Message.Contains("keepalive", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-021")]
	public async Task WithoutAnInterval_NothingIsSent()
	{
		await using WireServer server = new();
		Task serving = server.ServeAsync(Token);
		await using TestClient client = NewClient(server, interval: null);
		await using ISshConnection connection = await ConnectAsync(client);

		_time.Advance(TimeSpan.FromHours(1));
		await connection.SendGlobalRequestAsync(Marker(), Token);

		Assert.Equal(MARKER, (await server.NextRequestAsync(Token)).Name);
		Assert.False(serving.IsCompleted);
	}

	public void Dispose() => _timeout.Dispose();

	private static SshRequest Marker() => new(MARKER, ReadOnlyMemory<byte>.Empty, WantReply: true);

	private TestClient NewClient(WireServer server, TimeSpan? interval, ILoggerFactory? log = null) => new(
		server.Server.Connector,
		builder => builder
			.UseUnknownHostKeyPolicy(TestClient.OWNER, new AcceptingUnknownKeys())
			.UpdateKeepaliveOptions(TestClient.OWNER, options =>
			{
				options.Interval = interval;
				options.MaximumMissedReplies = 3;
			}),
		services =>
		{
			services.AddSingleton<TimeProvider>(_time);

			if (log is not null)
			{
				services.AddSingleton(log);
			}
		});

	private Task<ISshConnection> ConnectAsync(TestClient client) => client.ConnectAsync(PoolClient.Identity(), Token);
}
