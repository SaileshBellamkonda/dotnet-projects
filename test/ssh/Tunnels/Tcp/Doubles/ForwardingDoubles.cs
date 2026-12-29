// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Tunnels.Tcp.Doubles;

/// <summary>A policy that allows what a rule accepts and has nothing to say about the rest.</summary>
internal sealed class RulePolicy(Func<SshForwardingContext, bool> allow) : ISshForwardingPolicy
{
	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(allow(context) ? SshForwardingDecision.Allow : SshForwardingDecision.Abstain);
}

/// <summary>A forwarded connection over a carrier.</summary>
internal sealed class CarrierConnection(ISshCarrier carrier) : ISshForwardedConnection
{
	public Stream Stream => carrier.Stream;

	public SshForwardingEndpoint? Originator => null;

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => carrier.CompleteWritesAsync(cancellationToken);

	public ValueTask DisposeAsync() => carrier.DisposeAsync();

	/// <summary>Makes a connection to a target that sends every byte back.</summary>
	public static CarrierConnection Echoing()
	{
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		_ = EchoAsync(far);

		return new CarrierConnection(near);
	}

	private static async Task EchoAsync(InMemoryCarrier far)
	{
		await far.Stream.CopyToAsync(far.Stream);
		await far.CompleteWritesAsync();
	}
}

/// <summary>A connector that records what it is asked to reach.</summary>
internal sealed class RecordingConnector(
	Func<SshForwardingEndpoint, CancellationToken, ValueTask<ISshForwardedConnection>>? connect = null,
	string protocolName = SshTcpForwardingProtocol.PROTOCOL_NAME) : ISshForwardingConnector
{
	public string ProtocolName => protocolName;

	public ConcurrentQueue<SshForwardingEndpoint> Targets { get; } = new();

	public ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default)
	{
		Targets.Enqueue(target);

		return connect is null ? ValueTask.FromResult<ISshForwardedConnection>(CarrierConnection.Echoing()) : connect(target, cancellationToken);
	}
}

/// <summary>A listener factory that records its bindings and opens no socket.</summary>
internal sealed class RecordingListenerFactory : ISshForwardingListenerFactory
{
	public string ProtocolName => SshTcpForwardingProtocol.PROTOCOL_NAME;

	public ConcurrentQueue<SshForwardingEndpoint> Bindings { get; } = new();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the listener.")]
	public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
	{
		Bindings.Enqueue(binding);

		return ValueTask.FromResult<ISshForwardingListener>(new IdleListener(binding));
	}

	private sealed class IdleListener(SshForwardingEndpoint binding) : ISshForwardingListener
	{
		private readonly TaskCompletionSource<ISshForwardedConnection> _never = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public SshForwardingEndpoint Binding => binding;

		public ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default) => new(_never.Task.WaitAsync(cancellationToken));

		public ValueTask DisposeAsync()
		{
			_never.TrySetException(new ObjectDisposedException(nameof(IdleListener)));

			return ValueTask.CompletedTask;
		}
	}
}

/// <summary>A target that takes a connection and never reads from it.</summary>
internal sealed class StalledConnection : ISshForwardedConnection
{
	private readonly StalledStream _stream = new();

	public Stream Stream => _stream;

	public SshForwardingEndpoint? Originator => null;

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask DisposeAsync() => _stream.DisposeAsync();

	private sealed class StalledStream : Stream
	{
		private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			await _closed.Task.WaitAsync(cancellationToken);

			return 0;
		}

		public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
			await _closed.Task.WaitAsync(cancellationToken);

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Flush()
		{
		}

		protected override void Dispose(bool disposing)
		{
			_closed.TrySetResult();
			base.Dispose(disposing);
		}
	}
}

/// <summary>A forwarding protocol as a consumer would add one, under a name of its own domain.</summary>
internal sealed class TunnelProtocol : ISshForwardingProtocol
{
	public const string PROTOCOL_NAME = "tunnel@example.com";

	public string Name => PROTOCOL_NAME;

	public string DirectChannelType => PROTOCOL_NAME;

	public string ForwardedChannelType => "forwarded-tunnel@example.com";

	public string ListenRequestName => "tunnel-forward@example.com";

	public string CancelRequestName => "cancel-tunnel-forward@example.com";

	public ReadOnlyMemory<byte> EncodeChannelOpen(SshForwardingOpen open) => new PeerDataWriter().WriteString(open.Target.Address).ToArray();

	public SshForwardingOpen DecodeChannelOpen(ReadOnlySpan<byte> data) =>
		new(new SshForwardingEndpoint(new PeerDataReader(data.ToArray()).ReadText(), 0), new SshForwardingEndpoint(string.Empty, 0));

	public ReadOnlyMemory<byte> EncodeBinding(SshForwardingEndpoint binding) => new PeerDataWriter().WriteString(binding.Address).ToArray();

	public SshForwardingEndpoint DecodeBinding(ReadOnlySpan<byte> data) => new(new PeerDataReader(data.ToArray()).ReadText(), 0);

	public ReadOnlyMemory<byte> EncodeListenReply(SshForwardingEndpoint requested, SshForwardingEndpoint bound) => default;

	public SshForwardingEndpoint DecodeListenReply(SshForwardingEndpoint requested, ReadOnlySpan<byte> data) => requested;
}

/// <summary>Takes any key, with one attribute on it.</summary>
internal sealed class OneRestriction(SshAuthorizedKeyOption option) : ISshPublicKeyVerifier
{
	public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPublicKeyVerification { Accepted = true, Options = [option] });
}
