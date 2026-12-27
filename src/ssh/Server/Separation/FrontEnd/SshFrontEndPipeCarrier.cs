// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipes;
using System.Net;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Separation.FrontEnd;

/// <summary>A connection that a Windows front end passed over the feed pipe.</summary>
/// <remarks>
/// <para>
/// The pipe is an instance of the listener, so it never leaves the server: whoever holds a server end can disconnect it and
/// wait for the next client of the feed. The server relays it, without reading what is in it, to a network process over a
/// pair of its own.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class SshFrontEndPipeCarrier(NamedPipeServerStream stream, string frontEnd, Action closed) : ISshFrontEndCarrier
{
	private Action? _closed = closed;

	public string FrontEndUser { get; } = frontEnd;

	public Stream Stream => stream;

	public EndPoint? RemoteEndPoint => null;

	public EndPoint? LocalEndPoint => null;

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		return ValueTask.CompletedTask;
	}

	public async ValueTask DisposeAsync()
	{
		await stream.DisposeAsync().ConfigureAwait(false);
		Interlocked.Exchange(ref _closed, value: null)?.Invoke();
	}
}
