// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>The sessions of one server that can outlive their connection, kept across its configurations.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshServerDetachedSessions(Func<bool> mayHold) : ISshServerDetachableSessions
{
	private readonly Lock _gate = new();
	private readonly HashSet<ISshServerDetachableSession> _sessions = [];

	public bool MayHold => mayHold();

	public TResult Use<TResult>(Func<ICollection<ISshServerDetachableSession>, TResult> action)
	{
		ArgumentNullException.ThrowIfNull(action);

		lock (_gate)
		{
			return action(_sessions);
		}
	}

	/// <summary>Gets the entries of the held sessions, one for each lost connection.</summary>
	public IReadOnlyList<SshServerConnectionInfo> Held()
	{
		SshServerConnectionInfo[] entries = Use(static sessions => sessions.Select(static session => session.Held).OfType<SshServerConnectionInfo>().ToArray());

		return
		[
			.. entries
				.GroupBy(static entry => entry.ConnectionId, StringComparer.Ordinal)
				.Select(static group => new SshServerConnectionInfo
				{
					ConnectionId = group.Key,
					Started = group.First().Started,
					RemoteEndPoint = group.First().RemoteEndPoint,
					User = group.First().User,
					Channels = [.. group.SelectMany(static entry => entry.Channels)],
					Held = true,
				}),
		];
	}

	/// <summary>Ends the held sessions of a lost connection, or all sessions.</summary>
	/// <param name="connectionId">The lost connection, or <see langword="null"/> for every session.</param>
	/// <returns>Whether any session was ended.</returns>
	public Task<bool> EndAsync(string? connectionId) => EndAsync(
		session => connectionId is null || string.Equals(session.Held?.ConnectionId, connectionId, StringComparison.Ordinal));

	/// <summary>Ends every held session.</summary>
	public Task<bool> EndHeldAsync() => EndAsync(static session => session.Held is not null);

	private async Task<bool> EndAsync(Func<ISshServerDetachableSession, bool> which)
	{
		ISshServerDetachableSession[] ended = Use(sessions => sessions.Where(which).ToArray());
		await Task.WhenAll(ended.Select(static session => session.EndAsync().AsTask())).ConfigureAwait(false);

		return ended.Length > 0;
	}
}
