// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The keys an agent holds, with what each was added under.
/// </summary>
/// <remarks>
/// <para>
/// A signer is disposed once nothing holds it: not an entry, and not a request that still signs with it.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 5.2, 5.4 and 5.5.
/// </para>
/// </remarks>
internal sealed class SshAgentKeys(TimeProvider time, int maximumCount, int maximumListLength, Action<Exception> disposalFailed)
{
	// The type and the count that come before the keys of a list.
	private const int LIST_HEADER = 1 + sizeof(uint);

	// The longest wait a timer takes; a longer lifetime is waited for in parts.
	private static readonly TimeSpan LongestWait = TimeSpan.FromDays(30);

	private readonly Lock _gate = new();
	private readonly List<SshAgentKey> _keys = [];
	private readonly Dictionary<ISshSigner, int> _holders = new(ReferenceEqualityComparer.Instance);
	private bool _closed;

	/// <summary>
	/// Adds a key, or replaces the entry of the same public key. A key that is not taken is disposed, as is every key
	/// when <paramref name="take"/> is <see langword="false"/>.
	/// </summary>
	public ValueTask<bool> AddAsync(SshAgentKey key, bool take = true) => ChangeAsync(dropped =>
	{
		Hold(key.Signer);
		int index = IndexOf(key.Signer.PublicKey.Blob.Span);

		if (!take || _closed || (index < 0 && _keys.Count >= maximumCount) || ListLength(index) + Length(key) > maximumListLength)
		{
			Release(key.Signer, dropped);

			return false;
		}

		key.Added = time.GetTimestamp();

		if (index < 0)
		{
			_keys.Add(key);
		}
		else
		{
			Retire(_keys[index], dropped);
			_keys[index] = key;
		}

		if (key.Lifetime is TimeSpan lifetime)
		{
			key.Timer = time.CreateTimer(Expired, key, Wait(lifetime), Timeout.InfiniteTimeSpan);
		}

		return true;
	});

	/// <summary>Removes the key with this public key blob, when it is held.</summary>
	public ValueTask<bool> RemoveAsync(ReadOnlyMemory<byte> blob) => ChangeAsync(dropped => RemoveWhere(key => Matches(key, blob.Span), dropped));

	/// <summary>Removes every key that was loaded from this token library.</summary>
	public ValueTask<bool> RemoveLibraryAsync(string library) =>
		ChangeAsync(dropped => RemoveWhere(key => string.Equals(key.Library, library, StringComparison.Ordinal), dropped));

	/// <summary>Removes every key.</summary>
	public ValueTask<bool> RemoveAllAsync() => ChangeAsync(dropped => RemoveWhere(static _ => true, dropped));

	/// <summary>Gets the public key blob and the comment of each key, in the order they were added.</summary>
	public ValueTask<IReadOnlyList<(ReadOnlyMemory<byte> Blob, byte[] Comment)>> ListAsync() =>
		ChangeAsync<IReadOnlyList<(ReadOnlyMemory<byte> Blob, byte[] Comment)>>(_ => [.. _keys.Select(static key => (key.Signer.PublicKey.Blob, key.Comment))]);

	/// <summary>
	/// Gets a key to sign with, which <see cref="ReturnAsync"/> gives back, or <see langword="null"/> when it is not held.
	/// </summary>
	public ValueTask<SshAgentKey?> BorrowAsync(ReadOnlyMemory<byte> blob) => ChangeAsync(_ =>
	{
		int index = IndexOf(blob.Span);

		if (index < 0)
		{
			return null;
		}

		_keys[index].Users++;

		return _keys[index];
	});

	/// <summary>Gives back a borrowed key.</summary>
	public ValueTask<bool> ReturnAsync(SshAgentKey key) => ChangeAsync(dropped =>
	{
		if (--key.Users == 0 && key.Removed)
		{
			Release(key.Signer, dropped);
		}

		return true;
	});

	/// <summary>Removes every key and takes no more.</summary>
	public ValueTask<bool> CloseAsync() => ChangeAsync(dropped =>
	{
		_closed = true;

		return RemoveWhere(static _ => true, dropped);
	});

	private static int Length(SshAgentKey key) => sizeof(uint) + key.Signer.PublicKey.Blob.Length + sizeof(uint) + key.Comment.Length;

	private static bool Matches(SshAgentKey key, ReadOnlySpan<byte> blob) => key.Signer.PublicKey.Blob.Span.SequenceEqual(blob);

	private static TimeSpan Wait(TimeSpan remaining) => remaining < LongestWait ? remaining : LongestWait;

	// Every change first drops what has outlived its lifetime, so that a timer that is late lets nothing be used.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A key that fails to be disposed must not keep the others.")]
	private async ValueTask<T> ChangeAsync<T>(Func<List<ISshSigner>, T> change)
	{
		List<ISshSigner> dropped = [];
		T result;

		lock (_gate)
		{
			RemoveWhere(HasExpired, dropped);
			result = change(dropped);
		}

		foreach (ISshSigner signer in dropped)
		{
			try
			{
				if (signer is IAsyncDisposable asynchronous)
				{
					await asynchronous.DisposeAsync().ConfigureAwait(false);
				}
				else
				{
					(signer as IDisposable)?.Dispose();
				}
			}
			catch (Exception exception)
			{
				disposalFailed(exception);
			}
		}

		return result;
	}

	private void Expired(object? state)
	{
		SshAgentKey key = (SshAgentKey)state!;

		// The change drops the key when its time is over; a long lifetime has the next part to wait for.
		_ = ChangeAsync(_ =>
		{
			if (!key.Removed && key.Lifetime is TimeSpan lifetime)
			{
				key.Timer?.Change(Wait(lifetime - time.GetElapsedTime(key.Added)), Timeout.InfiniteTimeSpan);
			}

			return true;
		}).AsTask();
	}

	private bool HasExpired(SshAgentKey key) => key.Lifetime is TimeSpan lifetime && time.GetElapsedTime(key.Added) >= lifetime;

	private int IndexOf(ReadOnlySpan<byte> blob)
	{
		for (int index = 0; index < _keys.Count; index++)
		{
			if (Matches(_keys[index], blob))
			{
				return index;
			}
		}

		return -1;
	}

	// The length of the list without the entry that is about to be replaced.
	private long ListLength(int replaced)
	{
		long length = LIST_HEADER;

		for (int index = 0; index < _keys.Count; index++)
		{
			if (index != replaced)
			{
				length += Length(_keys[index]);
			}
		}

		return length;
	}

	private bool RemoveWhere(Func<SshAgentKey, bool> gone, List<ISshSigner> dropped)
	{
		bool removed = false;

		for (int index = _keys.Count - 1; index >= 0; index--)
		{
			if (gone(_keys[index]))
			{
				Retire(_keys[index], dropped);
				_keys.RemoveAt(index);
				removed = true;
			}
		}

		return removed;
	}

	private void Retire(SshAgentKey key, List<ISshSigner> dropped)
	{
		key.Removed = true;
		key.Timer?.Dispose();

		if (key.Users == 0)
		{
			Release(key.Signer, dropped);
		}
	}

	private void Hold(ISshSigner signer) => _holders[signer] = _holders.GetValueOrDefault(signer) + 1;

	// A provider can hand out the same signer again, so it is disposed only with its last holder.
	private void Release(ISshSigner signer, List<ISshSigner> dropped)
	{
		if (--_holders[signer] == 0)
		{
			_ = _holders.Remove(signer);
			dropped.Add(signer);
		}
	}
}

/// <summary>
/// One key of an agent.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 sections 5.2 and 5.2.7.
/// </para>
/// </remarks>
internal sealed class SshAgentKey(ISshSigner signer, byte[] comment)
{
	public ISshSigner Signer => signer;

	/// <summary>Gets the comment as it was sent, which is what a list gives back.</summary>
	public byte[] Comment => comment;

	/// <summary>Gets the token library the key was loaded from.</summary>
	public string? Library { get; init; }

	public bool Confirm { get; init; }

	public TimeSpan? Lifetime { get; init; }

	public long Added { get; set; }

	public ITimer? Timer { get; set; }

	/// <summary>Gets or sets how many requests are signing with the key.</summary>
	public int Users { get; set; }

	public bool Removed { get; set; }
}
