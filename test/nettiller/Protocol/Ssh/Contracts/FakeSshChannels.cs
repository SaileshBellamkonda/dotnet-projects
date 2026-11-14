// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// An in-memory <see cref="ISshChannelProvider"/> that follows the contract the way a carrier must: it states what it supports, fails fast beyond its channel budget, and refuses what it cannot open.
/// </summary>
internal sealed class FakeSshChannelProvider(SshChannelCapabilities capabilities) : ISshChannelProvider
{
	private int _open;

	/// <summary>Gets the commands that were opened.</summary>
	internal List<string> Commands { get; } = [];

	/// <inheritdoc/>
	public SshChannelCapabilities Capabilities { get; } = capabilities;

	/// <inheritdoc/>
	public ValueTask<ISshChannel> OpenExecAsync(string command, SshChannelOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);
		Commands.Add(command);
		return Open(SshChannelKind.Exec, options, cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask<ISshChannel> OpenSubsystemAsync(string subsystem, SshChannelOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(subsystem);
		return Open(SshChannelKind.Subsystem, options, cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask<ISshChannel> OpenDirectTcpIpAsync(string host, int port, SshChannelOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(host);
		return Open(SshChannelKind.DirectTcpIp, options, cancellationToken);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The channel is returned to the caller, who owns it.")]
	private ValueTask<ISshChannel> Open(SshChannelKind kind, SshChannelOptions? options, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (!Capabilities.Supports(kind))
		{
			throw new DeviceUnsupportedException("This SSH carrier cannot open that kind of channel.");
		}

		// The shell channel counts against the connection's limit, so the provider may hold one fewer.
		if (Interlocked.Increment(ref _open) >= Capabilities.MaxConcurrentChannels)
		{
			Interlocked.Decrement(ref _open);
			throw new DeviceBusyException("The connection allows no further channel.");
		}

		return ValueTask.FromResult<ISshChannel>(new FakeSshChannel(kind, () => Interlocked.Decrement(ref _open)));
	}
}

/// <summary>
/// An in-memory channel: what is written to it can be read back, standard error is a separate stream for an exec channel, and the exit status is known when the channel is completed.
/// </summary>
internal sealed class FakeSshChannel(SshChannelKind kind, Action released) : ISshChannel
{
	private readonly MemoryStream _stream = new();

	private bool _disposed;

	/// <summary>Gets whether the writing direction was completed.</summary>
	internal bool WritingCompleted { get; private set; }

	/// <inheritdoc/>
	public SshChannelKind Kind { get; } = kind;

	/// <inheritdoc/>
	public Stream Stream => _stream;

	/// <inheritdoc/>
	public Stream? ErrorStream { get; } = kind == SshChannelKind.Exec ? new MemoryStream() : null;

	/// <inheritdoc/>
	public ValueTask CompleteWritingAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		WritingCompleted = true;
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public ValueTask<SshChannelExit> WaitForExitAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		return ValueTask.FromResult(Kind == SshChannelKind.Exec ? new SshChannelExit { ExitStatus = 7 } : new SshChannelExit());
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		if (!_disposed)
		{
			_disposed = true;
			_stream.Dispose();
			ErrorStream?.Dispose();
			released();
		}

		return ValueTask.CompletedTask;
	}
}
