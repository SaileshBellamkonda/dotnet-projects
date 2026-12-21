// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Keeps the exchanges of the credentials that are in use, or were a short time ago, so that calls with one credential share its connections and no other credential does.
/// </summary>
/// <remarks>
/// What <see cref="Take"/> returns is given back with its <see cref="IDisposable.Dispose"/>. An exchange that nothing holds for <see cref="IdleTimeout"/> is disposed, with the credential it holds.
/// </remarks>
internal sealed class RestConfExchangePool : IDisposable
{
	/// <summary>How long an exchange that nothing holds is kept.</summary>
	internal static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(1);

	/// <summary>How many exchanges are kept.</summary>
	internal const int MAX_ENTRIES = 64;

	private readonly Lock _gate = new();

	private readonly Dictionary<RestConfExchangeKey, Entry> _entries = [];

	private bool _disposed;

	/// <summary>Takes the exchange of a key, or makes one.</summary>
	/// <param name="key">What the exchange is made for.</param>
	/// <param name="time">The clock of the idle time.</param>
	/// <param name="create">Makes the exchange when there is none.</param>
	/// <returns>The exchange, to be disposed when it is no longer needed.</returns>
	internal IRestConfExchange Take(RestConfExchangeKey key, TimeProvider time, Func<IRestConfExchange> create)
	{
		lock (_gate)
		{
			if (!_entries.TryGetValue(key, out Entry? entry))
			{
				entry = new(create());
				if (!_disposed && MakeRoom())
				{
					_entries.Add(key, entry);
				}
			}

			entry.Holders++;
			entry.Expiry?.Dispose();
			entry.Expiry = null;
			return new Lent(this, key, entry, time);
		}
	}

	public void Dispose()
	{
		lock (_gate)
		{
			_disposed = true;
			foreach ((RestConfExchangeKey key, Entry entry) in _entries.ToArray())
			{
				_ = _entries.Remove(key);
				if (entry.Holders == 0)
				{
					End(entry);
				}
			}
		}
	}

	private static void End(Entry entry)
	{
		entry.Expiry?.Dispose();
		entry.Exchange.Dispose();
	}

	// Under the gate. An exchange that nothing holds gives way; with all of them held, the new one is not kept.
	private bool MakeRoom()
	{
		if (_entries.Count < MAX_ENTRIES)
		{
			return true;
		}

		foreach ((RestConfExchangeKey key, Entry entry) in _entries)
		{
			if (entry.Holders == 0)
			{
				_ = _entries.Remove(key);
				End(entry);
				return true;
			}
		}

		return false;
	}

	private bool IsKept(RestConfExchangeKey key, Entry entry) => _entries.TryGetValue(key, out Entry? kept) && ReferenceEquals(kept, entry);

	private void GiveBack(RestConfExchangeKey key, Entry entry, TimeProvider time)
	{
		lock (_gate)
		{
			if (--entry.Holders > 0)
			{
				return;
			}

			if (IsKept(key, entry))
			{
				entry.Expiry = time.CreateTimer(_ => Expire(key, entry), state: null, IdleTimeout, Timeout.InfiniteTimeSpan);
			}
			else
			{
				End(entry);
			}
		}
	}

	private void Expire(RestConfExchangeKey key, Entry entry)
	{
		lock (_gate)
		{
			if (entry.Holders == 0 && IsKept(key, entry))
			{
				_ = _entries.Remove(key);
				End(entry);
			}
		}
	}

	private sealed class Entry(IRestConfExchange exchange)
	{
		internal IRestConfExchange Exchange => exchange;

		internal int Holders { get; set; }

		internal ITimer? Expiry { get; set; }
	}

	// What one holder has of a shared exchange.
	private sealed class Lent(RestConfExchangePool pool, RestConfExchangeKey key, Entry entry, TimeProvider time) : IRestConfExchange
	{
		private int _returned;

		public Task<RestConfMessage> SendAsync(RestConfMessage request, CancellationToken cancellationToken)
		{
			ObjectDisposedException.ThrowIf(Volatile.Read(ref _returned) != 0, this);
			return entry.Exchange.SendAsync(request, cancellationToken);
		}

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _returned, 1) == 0)
			{
				pool.GiveBack(key, entry, time);
			}
		}
	}
}

/// <summary>
/// What an exchange is made for: the credential, the address and the options that shaped its handler.
/// </summary>
/// <param name="Credential">The key of the credential.</param>
/// <param name="Origin">The scheme, host and port.</param>
/// <param name="Options">The options, compared by reference, so that a reload gives a new exchange.</param>
internal readonly record struct RestConfExchangeKey(string Credential, string Origin, RestConfOptions Options);
