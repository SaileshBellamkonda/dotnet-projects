// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Models;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Sends traffic on a connection at a fixed interval, so that firewalls and address translations keep it open.
/// </summary>
/// <remarks>
/// The traffic is a global request that asks for no reply (RFC 4254 section 4), so a device that is quiet and never answers is not dropped; a dead peer is found by the read timeouts of the session.
/// </remarks>
internal static class SshKeepAlive
{
	private const string REQUEST_NAME = "keepalive@openssh.com";

	/// <summary>Sends until the token is canceled or the connection ends.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="interval">The time between two requests.</param>
	/// <param name="timeProvider">The clock the interval is measured with.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the sending ended. It never faults.</returns>
	internal static async Task RunAsync(ISshConnection connection, TimeSpan interval, TimeProvider timeProvider, CancellationToken cancellationToken)
	{
		try
		{
			while (!connection.Closed.IsCompleted)
			{
				await Task.Delay(interval, timeProvider, cancellationToken).ConfigureAwait(false);
				_ = await connection.SendGlobalRequestAsync(new SshRequest(REQUEST_NAME, default, WantReply: false), cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception ex) when (ex is OperationCanceledException or SshException or ObjectDisposedException or IOException or InvalidOperationException)
		{
			// The connection is ending, which whoever uses it learns for itself.
		}
	}
}
