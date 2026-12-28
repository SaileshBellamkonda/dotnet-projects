// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using FluentFTP;
using FluentFTP.Client.BaseClient;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>The control connection of a session, which stops reading past a limit.</summary>
/// <param name="client">The client of the session.</param>
/// <param name="limit">The most bytes the server may send between two commands.</param>
/// <remarks>
/// FluentFTP collects a reply line until its line break comes, however long that takes, so a server could fill the memory of the worker. Only
/// the asynchronous reads and writes are counted, which are the ones the asynchronous client uses.
/// </remarks>
internal sealed class BoundedControlStream(BaseFtpClient client, long limit) : FtpSocketStream(client)
{
	private readonly long _limit = limit;
	private long _left = limit;

	/// <inheritdoc/>
	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token)
	{
		// A command; a session sends as many as its step needs, so the limit is for what answers each one
		_left = _limit;
		return base.WriteAsync(buffer, offset, count, token);
	}

	/// <inheritdoc/>
	public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
		=> Count(await base.ReadAsync(buffer.AsMemory(offset, count), token).ConfigureAwait(false));

	/// <inheritdoc/>
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token)
		=> Count(await base.ReadAsync(buffer, token).ConfigureAwait(false));

	private int Count(int read)
	{
		_left -= read;
		return _left >= 0 ? read : throw new FtpReplyLimitException();
	}
}
