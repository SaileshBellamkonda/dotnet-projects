// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>
/// The output of one connection: the session channels that run a program and whoever observes what they write.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshServerOutput(ILogger logger)
{
	private readonly Lock _gate = new();
	private readonly List<ISshChannel> _channels = [];

	// Replaced, never changed, so that output is handed on without the gate.
	private volatile Observation[] _observations = [];
	private bool _ended;

	/// <summary>Gives the channel a program writes to, whose output is observed on its way.</summary>
	public ISshChannel Attach(ISshChannel channel)
	{
		Watch(channel);
		ObservedChannel observed = new(channel, this);

		_ = channel.Closed.ContinueWith(
			_ => observed.Output.Detach(channel),
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);

		return observed;
	}

	/// <summary>Takes over a channel another connection attached, so that it is observed here from now on.</summary>
	public void Adopt(ISshChannel attached)
	{
		if (attached is ObservedChannel observed)
		{
			observed.Output.Detach(observed.Inner);
			observed.Output = this;
			Watch(observed.Inner);
		}
	}

	private void Watch(ISshChannel channel)
	{
		Observation[] told;

		lock (_gate)
		{
			_channels.Add(channel);
			told = _observations;
		}

		foreach (Observation observation in told)
		{
			_ = TellAsync(channel, observation.Notice);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the observation.")]
	public IDisposable? Observe(ISshSessionOutputObserver observer, ReadOnlyMemory<byte> notice)
	{
		Observation observation = new(this, observer, notice.ToArray());
		ISshChannel[] running;

		lock (_gate)
		{
			if (_ended)
			{
				return null;
			}

			_observations = [.. _observations, observation];
			running = [.. _channels];
		}

		foreach (ISshChannel channel in running)
		{
			_ = TellAsync(channel, observation.Notice);
		}

		return observation;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An observer is a plug-in; the connection ends whatever it does.")]
	public void End()
	{
		Observation[] observations;

		lock (_gate)
		{
			_ended = true;
			observations = _observations;
			_observations = [];
		}

		foreach (Observation observation in observations)
		{
			try
			{
				observation.Observer.OnEnded();
			}
			catch (Exception exception)
			{
				Failed(exception);
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An observer is a plug-in; the session goes on whatever it does.")]
	private void Publish(ReadOnlySpan<byte> data)
	{
		foreach (Observation observation in _observations)
		{
			try
			{
				observation.Observer.OnOutput(data);
			}
			catch (Exception exception)
			{
				observation.Dispose();
				Failed(exception);
			}
		}
	}

	private void Detach(ISshChannel channel)
	{
		lock (_gate)
		{
			_ = _channels.Remove(channel);
		}
	}

	private void Remove(Observation observation)
	{
		lock (_gate)
		{
			_observations = [.. _observations.Where(other => other != observation)];
		}
	}

	private void Failed(Exception exception) =>
		SshServerLog.PluginFailed(logger, "session output observer", SshServerTelemetry.ErrorType(exception));

	// A client that takes nothing holds this task only, until its channel closes.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes this task, and a channel that is ending takes no notice.")]
	private async Task TellAsync(ISshChannel channel, ReadOnlyMemory<byte> notice)
	{
		if (notice.IsEmpty)
		{
			return;
		}

		try
		{
			await channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR).WriteAsync(notice).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			SshServerLog.PluginFailed(logger, "session notice", SshServerTelemetry.ErrorType(exception));
		}
	}

	private sealed class Observation(SshServerOutput output, ISshSessionOutputObserver observer, ReadOnlyMemory<byte> notice) : IDisposable
	{
		public ISshSessionOutputObserver Observer => observer;

		public ReadOnlyMemory<byte> Notice => notice;

		public void Dispose() => output.Remove(this);
	}

	private sealed class ObservedChannel(ISshChannel inner, SshServerOutput output) : ISshChannel
	{
		private readonly ConcurrentDictionary<uint, Stream> _extended = new();
		private ObservedStream? _stream;
		private volatile SshServerOutput _output = output;

		public ISshChannel Inner => inner;

		/// <summary>Gets or sets the output of the connection that has the channel now.</summary>
		public SshServerOutput Output
		{
			get => _output;
			set => _output = value;
		}

		public ISshConnection Connection => inner.Connection;

		public string ChannelType => inner.ChannelType;

		public ReadOnlyMemory<byte> PeerData => inner.PeerData;

		public Task Closed => inner.Closed;

		public Stream Stream => LazyInitializer.EnsureInitialized(ref _stream, () => new ObservedStream(inner.Stream, this));

		public Stream GetExtendedDataStream(uint dataType) => _extended.GetOrAdd(
			dataType,
			static (type, given) => new ObservedStream(given.Inner.GetExtendedDataStream(type), given),
			this);

		public ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default) =>
			inner.SendRequestAsync(request, cancellationToken);

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => inner.CompleteWritesAsync(cancellationToken);

		public ValueTask DisposeAsync() => inner.DisposeAsync();
	}

	private sealed class ObservedStream(Stream inner, ObservedChannel owner) : Stream
	{
		public override bool CanRead => inner.CanRead;

		public override bool CanSeek => false;

		public override bool CanWrite => inner.CanWrite;

		public override long Length => throw new NotSupportedException();

		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			inner.ReadAsync(buffer, cancellationToken);

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			inner.ReadAsync(buffer, offset, count, cancellationToken);

		public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			owner.Output.Publish(buffer.Span);

			return inner.WriteAsync(buffer, cancellationToken);
		}

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
		{
			ValidateBufferArguments(buffer, offset, count);

			return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
		}

		public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

		public override void Flush() => inner.Flush();

		public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				inner.Dispose();
			}

			base.Dispose(disposing);
		}
	}
}
