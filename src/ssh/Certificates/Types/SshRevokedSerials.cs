// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Collections.Immutable;

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>A set of serial numbers that may be changed while logins read it.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshRevokedSerials : ISet<ulong>
{
	private ImmutableHashSet<ulong> _serials = [];

	public int Count => _serials.Count;

	public bool IsReadOnly => false;

	public bool Contains(ulong item) => Volatile.Read(ref _serials).Contains(item);

	public bool Add(ulong item) => ImmutableInterlocked.Update(ref _serials, static (set, added) => set.Add(added), item);

	void ICollection<ulong>.Add(ulong item) => Add(item);

	public bool Remove(ulong item) => ImmutableInterlocked.Update(ref _serials, static (set, removed) => set.Remove(removed), item);

	public void Clear() => Interlocked.Exchange(ref _serials, []);

	public void UnionWith(IEnumerable<ulong> other) => Change(other, static (set, items) => set.Union(items));

	public void ExceptWith(IEnumerable<ulong> other) => Change(other, static (set, items) => set.Except(items));

	public void IntersectWith(IEnumerable<ulong> other) => Change(other, static (set, items) => set.Intersect(items));

	public void SymmetricExceptWith(IEnumerable<ulong> other) => Change(other, static (set, items) => set.SymmetricExcept(items));

	public bool IsSubsetOf(IEnumerable<ulong> other) => _serials.IsSubsetOf(other);

	public bool IsSupersetOf(IEnumerable<ulong> other) => _serials.IsSupersetOf(other);

	public bool IsProperSubsetOf(IEnumerable<ulong> other) => _serials.IsProperSubsetOf(other);

	public bool IsProperSupersetOf(IEnumerable<ulong> other) => _serials.IsProperSupersetOf(other);

	public bool Overlaps(IEnumerable<ulong> other) => _serials.Overlaps(other);

	public bool SetEquals(IEnumerable<ulong> other) => _serials.SetEquals(other);

	public void CopyTo(ulong[] array, int arrayIndex) => ((ICollection<ulong>)_serials).CopyTo(array, arrayIndex);

	public IEnumerator<ulong> GetEnumerator() => ((IEnumerable<ulong>)_serials).GetEnumerator();

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	private void Change(IEnumerable<ulong> other, Func<ImmutableHashSet<ulong>, ulong[], ImmutableHashSet<ulong>> change)
	{
		ArgumentNullException.ThrowIfNull(other);

		// Read once, since the change may be applied again when another one came between.
		ulong[] items = [.. other];
		_ = ImmutableInterlocked.Update(ref _serials, change, items);
	}
}
