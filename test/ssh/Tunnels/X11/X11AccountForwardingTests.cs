// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.TestKit;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Tunnels.X11.Tests;

/// <summary>What X11 forwarding takes from the other sides of a server with operating system accounts.</summary>
/// <remarks>Specification: RFC 4254 section 6.3; X Window System Protocol, "Connection Setup".</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carriers are in memory.")]
public sealed class X11AccountForwardingTests
{
	private static readonly byte[] Cookie = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-ACCOUNTS-141")]
	public async Task Answer_OtherThanADisplayOnTheLoopback_IsRefused()
	{
		SshAccountForwardingRequest asked = await ReadAsync(single: false);

		Assert.True(asked.IsAnswer(new SshForwardingEndpoint("127.0.0.1", 6010)));
		Assert.False(asked.IsAnswer(new SshForwardingEndpoint("0.0.0.0", 6010)));
		Assert.False(asked.IsAnswer(new SshForwardingEndpoint("127.0.0.1", 5999)));
		Assert.False(asked.IsAnswer(new SshForwardingEndpoint("127.0.0.1", 65536)));
		Assert.Equal(["127.0.0.1:10", "unix:10"], asked.Authority!.Names(new SshForwardingEndpoint("127.0.0.1", 6010)));
	}

	[Fact]
	[Trait("Case", "TC-ACCOUNTS-142")]
	public async Task Connection_WithoutTheCookie_IsNotGivenAndTakesNoPlace()
	{
		SshAccountForwardingRequest asked = await ReadAsync(single: true);
		Waiting listener = new();
		await using ISshForwardingListener admitting = asked.Admit!(listener);
		Task<ISshForwardedConnection> accepted = admitting.AcceptAsync(Token).AsTask();
		InMemoryCarrier silent = listener.Connect();
		InMemoryCarrier wrong = listener.Connect();
		await wrong.Stream.WriteAsync(Setup(new byte[16]), Token);

		// The one with another cookie is closed, and the listener goes on.
		Assert.Equal(0, await wrong.Stream.ReadAsync(new byte[1], Token).AsTask().WaitAsync(TimeSpan.FromSeconds(30), Token));
		Assert.False(accepted.IsCompleted);
		Assert.False(listener.Closed);

		InMemoryCarrier right = listener.Connect();
		byte[] sent = Setup(Cookie);
		await right.Stream.WriteAsync(sent, Token);
		await using ISshForwardedConnection program = await accepted.WaitAsync(TimeSpan.FromSeconds(30), Token);
		byte[] read = new byte[sent.Length];
		await program.Stream.ReadExactlyAsync(read, Token);

		// What was read to check is there again, and after the one connection nothing listens.
		Assert.Equal(sent, read);
		await listener.Disposed.WaitAsync(TimeSpan.FromSeconds(30), Token);
		await silent.DisposeAsync();
	}

	[Fact]
	[Trait("Case", "TC-ACCOUNTS-147")]
	public async Task SilentConnections_DoNotKeepAProgramOut()
	{
		// The time of a check never runs out here.
		SshAccountForwardingRequest asked = await ReadAsync(single: false, new StoppedTime());
		Waiting listener = new();
		await using ISshForwardingListener admitting = asked.Admit!(listener);
		Task<ISshForwardedConnection> accepted = admitting.AcceptAsync(Token).AsTask();
		InMemoryCarrier[] silent = [.. Enumerable.Range(0, 16).Select(_ => listener.Connect())];
		InMemoryCarrier right = listener.Connect();
		await right.Stream.WriteAsync(Setup(Cookie), Token);

		await using ISshForwardedConnection program = await accepted.WaitAsync(TimeSpan.FromSeconds(30), Token);
		// The oldest of the silent ones made room.
		Assert.Equal(0, await silent[0].Stream.ReadAsync(new byte[1], Token).AsTask().WaitAsync(TimeSpan.FromSeconds(30), Token));
	}

	private static byte[] Setup(byte[] cookie)
	{
		ReadOnlySpan<byte> name = "MIT-MAGIC-COOKIE-1"u8;
		byte[] setup = new byte[12 + 20 + 16];
		setup[0] = 0x6C;
		setup[2] = 11;
		setup[6] = (byte)name.Length;
		setup[8] = (byte)cookie.Length;
		name.CopyTo(setup.AsSpan(12));
		cookie.CopyTo(setup.AsSpan(32));

		return setup;
	}

	private static async Task<SshAccountForwardingRequest> ReadAsync(bool single, TimeProvider? time = null)
	{
		ServiceCollection services = new();

		if (time is not null)
		{
			_ = services.AddSingleton(time);
		}

		services.AddSshServer().ConfigureForwarding(static forwarding => forwarding.AddX11Forwarding("test"));
		await using ServiceProvider provider = services.BuildServiceProvider();
		ISshAccountForwarding forwarding = Assert.Single(provider.GetServices<ISshAccountForwarding>());
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteBoolean(single);
		writer.WriteString("MIT-MAGIC-COOKIE-1");
		writer.WriteString(Convert.ToHexStringLower(Cookie));
		writer.WriteUInt32(0);

		Assert.True(forwarding.TryRead(data.WrittenSpan.ToArray(), out SshAccountForwardingRequest? asked));

		return asked!;
	}

	private sealed class StoppedTime : TimeProvider
	{
		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Never();

		private sealed class Never : ITimer
		{
			public bool Change(TimeSpan dueTime, TimeSpan period) => true;

			public void Dispose()
			{
			}

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}

	private sealed class Waiting : ISshForwardingListener
	{
		private readonly Channel<ISshForwardedConnection> _programs = System.Threading.Channels.Channel.CreateUnbounded<ISshForwardedConnection>();
		private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public SshForwardingEndpoint Binding => new("127.0.0.1", 6010);

		public Task Disposed => _disposed.Task;

		public bool Closed => _disposed.Task.IsCompleted;

		public InMemoryCarrier Connect()
		{
			(InMemoryCarrier program, InMemoryCarrier accepted) = InMemoryCarrier.CreatePair();
			_ = _programs.Writer.TryWrite(new Accepted(accepted));

			return program;
		}

		public ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default) =>
			_programs.Reader.ReadAsync(cancellationToken);

		public ValueTask DisposeAsync()
		{
			_ = _disposed.TrySetResult();

			return ValueTask.CompletedTask;
		}
	}

	private sealed class Accepted(InMemoryCarrier carrier) : ISshForwardedConnection
	{
		public Stream Stream => carrier.Stream;

		public SshForwardingEndpoint? Originator => null;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => carrier.CompleteWritesAsync(cancellationToken);

		public ValueTask DisposeAsync() => carrier.DisposeAsync();
	}
}
