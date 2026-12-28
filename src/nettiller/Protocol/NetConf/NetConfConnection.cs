// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The connection of an endpoint lease: one session, which is closed with <c>close-session</c> when the lease or the pool disposes it.</summary>
/// <param name="session">The open session.</param>
/// <param name="logger">The logger of the connect.</param>
internal sealed class NetConfConnection(NetConfSession session, ILogger logger) : IAsyncDisposable
{
	/// <summary>Gets the session.</summary>
	internal NetConfSession Session => session;

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		if (!session.IsBroken && session.Locks.Any)
		{
			NetConfLog.LockNotReleased(logger);
		}

		return session.CloseAsync();
	}
}
