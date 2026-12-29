// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// Lets one change of a user's keys and certificates run at a time, so that what was checked still holds when the store
/// is written.
/// </summary>
/// <remarks>
/// <para>
/// There is a fixed number of gates, so users may share one. A store that others write to as well is not covered.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshPublicKeyGates
{
	private const int COUNT = 32;

	private readonly SemaphoreSlim[] _gates = [.. Enumerable.Range(0, COUNT).Select(static _ => new SemaphoreSlim(1, 1))];

	public async ValueTask<IDisposable> EnterAsync(string userName, CancellationToken cancellationToken)
	{
		SemaphoreSlim gate = _gates[(uint)StringComparer.Ordinal.GetHashCode(userName) % COUNT];
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

		return new Entry(gate);
	}

	private sealed class Entry(SemaphoreSlim gate) : IDisposable
	{
		public void Dispose() => gate.Release();
	}
}
