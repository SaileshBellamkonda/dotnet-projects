// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;

namespace GoldBull.Ssh.Tunnels.X11.Doubles;

/// <summary>The local display of a client, which records the connections made to it.</summary>
internal sealed class DisplayDouble : ISshX11Display
{
	private readonly Channel<InMemoryCarrier> _connections = System.Threading.Channels.Channel.CreateUnbounded<InMemoryCarrier>();
	private int _count;

	public static byte[] RealCookie { get; } = [0, 17, 34, 51, 68, 85, 102, 119, 136, 153, 170, 187, 204, 221, 238, 255];

	public string AuthenticationProtocol => "MIT-MAGIC-COOKIE-1";

	public ReadOnlyMemory<byte> Cookie => RealCookie;

	public int Screen => 3;

	/// <summary>Gets or sets whether nothing answers at the display.</summary>
	public bool Down { get; set; }

	public int Connections => Volatile.Read(ref _count);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the connection.")]
	public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default)
	{
		if (Down)
		{
			throw new IOException("No display listens there.");
		}

		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Interlocked.Increment(ref _count);
		_connections.Writer.TryWrite(far);

		return ValueTask.FromResult<ISshDuplex>(near);
	}

	/// <summary>Waits for the next connection and returns the display's end of it.</summary>
	public ValueTask<InMemoryCarrier> AcceptAsync(CancellationToken cancellationToken) => _connections.Reader.ReadAsync(cancellationToken);
}

/// <summary>A listener factory in the place of the display listener, fed by the test.</summary>
internal sealed class DisplayListenerFactory : ISshForwardingListenerFactory
{
	private readonly Channel<ISshForwardedConnection> _programs = System.Threading.Channels.Channel.CreateUnbounded<ISshForwardedConnection>();
	private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public string ProtocolName => SshX11ListenerFactory.PROTOCOL_NAME;

	public ConcurrentQueue<SshForwardingEndpoint> Bindings { get; } = new();

	/// <summary>Gets a task that completes when a listener is closed.</summary>
	public Task Disposed => _disposed.Task;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the listener.")]
	public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
	{
		Bindings.Enqueue(binding);

		return ValueTask.FromResult<ISshForwardingListener>(new Listener(this, binding));
	}

	/// <summary>Lets a program of the server connect to the forwarded display, and returns the program's end.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The accepted connection owns its carrier.")]
	public InMemoryCarrier Connect(SshForwardingEndpoint originator)
	{
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		_programs.Writer.TryWrite(new ProgramConnection(near, originator));

		return far;
	}

	private sealed class Listener(DisplayListenerFactory factory, SshForwardingEndpoint binding) : ISshForwardingListener
	{
		public SshForwardingEndpoint Binding => binding;

		public ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default) =>
			factory._programs.Reader.ReadAsync(cancellationToken);

		public ValueTask DisposeAsync()
		{
			factory._disposed.TrySetResult();

			return ValueTask.CompletedTask;
		}
	}

	private sealed class ProgramConnection(InMemoryCarrier carrier, SshForwardingEndpoint originator) : ISshForwardedConnection
	{
		public Stream Stream => carrier.Stream;

		public SshForwardingEndpoint? Originator => originator;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => carrier.CompleteWritesAsync(cancellationToken);

		public ValueTask DisposeAsync() => carrier.DisposeAsync();
	}
}
