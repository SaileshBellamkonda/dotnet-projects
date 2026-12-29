// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Runtime.CompilerServices;

using FluentFTP;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

// What bounds a silent server where the library does not: it times out reads, but no TLS handshake, write or close
internal sealed partial class FluentFtpConnection
{
	private const int PIECE_BYTES = 64 * 1024;

	// For an exchange without content, so the bound on the whole of it is one on silence
	private async Task<T> WithinIdleTimeAsync<T>(Func<CancellationToken, Task<T>> exchange, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = IdleLimit(cancellationToken);
		try
		{
			return await exchange(limit.Token).ConfigureAwait(false);
		}
		catch (Exception) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			throw new TimeoutException();
		}
	}

	// Each piece has the idle time, so a transfer may take as long as it moves
	private async Task WriteContentAsync(Stream source, Stream data, CancellationToken cancellationToken)
	{
		byte[] piece = new byte[PIECE_BYTES];
		int read;
		while ((read = await source.ReadAsync(piece, cancellationToken).ConfigureAwait(false)) > 0)
		{
			using CancellationTokenSource limit = IdleLimit(cancellationToken);
			await data.WriteAsync(piece.AsMemory(0, read), limit.Token).ConfigureAwait(false);
		}
	}

	private CancellationTokenSource IdleLimit(CancellationToken cancellationToken)
	{
		CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_rules.IdleTimeout);
		return limit;
	}

	// The library closes TLS with a blocking wait, which no token and no timeout reaches: a server that takes nothing would hold it for
	// ever. Closing the socket first ends that wait
	private static void Drop(Stream data) => SocketOf((FtpSocketStream)data)?.Dispose();

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_Socket")]
	private static extern Socket? SocketOf(FtpSocketStream stream);
}
