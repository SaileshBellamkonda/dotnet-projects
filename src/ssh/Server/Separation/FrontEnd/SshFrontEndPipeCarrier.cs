// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipes;
using System.Net;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.FrontEnd;

/// <summary>A connection that a Windows front end passed over the feed pipe.</summary>
/// <remarks>
/// <para>
/// The server hands the pipe to a network process without having used it, so that process can bind it to its own
/// completion port. The stream is made only when the server itself answers or relays the connection, after which the pipe
/// can no longer be handed over.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class SshFrontEndPipeCarrier(SafePipeHandle pipe, string frontEnd, Action closed) : ISshFrontEndCarrier
{
	private readonly Lock _gate = new();
	private SafePipeHandle? _pipe = pipe;
	private NamedPipeServerStream? _stream;
	private Action? _closed = closed;

	public string FrontEndUser { get; } = frontEnd;

	public Stream Stream
	{
		get
		{
			lock (_gate)
			{
				return _stream ??= new NamedPipeServerStream(
					PipeDirection.InOut,
					isAsync: true,
					isConnected: true,
					_pipe ?? throw new InvalidOperationException("The pipe of this connection was handed over."));
			}
		}
	}

	public EndPoint? RemoteEndPoint => null;

	public EndPoint? LocalEndPoint => null;

	/// <summary>Gives up the pipe, to be handed to another process.</summary>
	/// <returns>The handle, which the caller owns.</returns>
	/// <exception cref="IOException">Thrown when this process has used the pipe or given it up already.</exception>
	public SafePipeHandle Detach()
	{
		lock (_gate)
		{
			SafePipeHandle handle = _stream is null && _pipe is not null
				? _pipe
				: throw new IOException("The pipe of a front end connection can no longer be handed over.");
			_pipe = null;

			return handle;
		}
	}

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		return ValueTask.CompletedTask;
	}

	public async ValueTask DisposeAsync()
	{
		NamedPipeServerStream? stream;
		SafePipeHandle? handle;

		lock (_gate)
		{
			stream = _stream;
			handle = _pipe;
			_pipe = null;
		}

		if (stream is not null)
		{
			await stream.DisposeAsync().ConfigureAwait(false);
		}

		handle?.Dispose();
		Interlocked.Exchange(ref _closed, value: null)?.Invoke();
	}
}
