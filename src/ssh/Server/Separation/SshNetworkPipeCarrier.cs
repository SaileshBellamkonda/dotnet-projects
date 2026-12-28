// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>The client of a Windows network process that is connected over a pipe: a feed stream or a relay.</summary>
/// <remarks>
/// <para>
/// A named pipe has no half-close, so ending the writes does nothing; the other side reads the end when the carrier is
/// disposed of, after what is still buffered.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed class SshNetworkPipeCarrier(Stream stream, EndPoint? remoteEndPoint, EndPoint? localEndPoint) : ISshCarrier
{
	public Stream Stream { get; } = stream;

	public EndPoint? RemoteEndPoint { get; } = remoteEndPoint;

	public EndPoint? LocalEndPoint { get; } = localEndPoint;

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		return ValueTask.CompletedTask;
	}

	public ValueTask DisposeAsync() => Stream.DisposeAsync();
}
