// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>One gate for each user with a session, which changes to their files pass one at a time.</summary>
/// <remarks>
/// <para>
/// What a change adds or frees is worked out from the size a file has, so looking, counting and changing have to be one
/// step for all sessions of a user. A gate is gone with the last session of its user.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshSftpQuotaGates
{
	private readonly Lock _gate = new();
	private readonly Dictionary<string, Lease> _leases = new(StringComparer.Ordinal);

	/// <summary>Gets the gate of a user for a session, which gives it back by disposing of it.</summary>
	public Lease Join(string userName)
	{
		lock (_gate)
		{
			if (!_leases.TryGetValue(userName, out Lease? lease))
			{
				lease = new Lease(this, userName);
				_leases.Add(userName, lease);
			}

			lease.Sessions++;

			return lease;
		}
	}

	internal sealed class Lease(SshSftpQuotaGates gates, string userName) : IDisposable
	{
		public SemaphoreSlim Gate { get; } = new(1);

		public int Sessions { get; set; }

		public void Dispose()
		{
			lock (gates._gate)
			{
				if (--Sessions == 0)
				{
					_ = gates._leases.Remove(userName);
					Gate.Dispose();
				}
			}
		}
	}
}
