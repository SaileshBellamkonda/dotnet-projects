// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>Bounds what runs at once for each of the keys, and forgets a key that nothing uses.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshKeyReaderSlots(int perKey)
{
	private readonly Lock _gate = new();
	private readonly Dictionary<string, Slot> _slots = new(StringComparer.Ordinal);

	/// <summary>Waits for one of the slots of a key.</summary>
	/// <returns>What gives the slot back, to be called once.</returns>
	public async Task<Action> EnterAsync(string key, CancellationToken cancellationToken)
	{
		Slot? slot;

		lock (_gate)
		{
			if (!_slots.TryGetValue(key, out slot))
			{
				_slots[key] = slot = new Slot(Math.Max(1, perKey));
			}

			slot.Users++;
		}

		try
		{
			await slot.Free.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			Forget(key, slot);

			throw;
		}

		return () =>
		{
			_ = slot.Free.Release();
			Forget(key, slot);
		};
	}

	private void Forget(string key, Slot slot)
	{
		lock (_gate)
		{
			if (--slot.Users == 0)
			{
				_ = _slots.Remove(key);
			}
		}
	}

	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
	private sealed class Slot(int count)
	{
		public SemaphoreSlim Free { get; } = new(count);

		public int Users { get; set; }
	}
}
