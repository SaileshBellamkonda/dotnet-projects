// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Keeps user keys, whose derivation hashes a megabyte, and clears them when they leave.</summary>
/// <remarks>
/// An entry is found by the protocol and a keyed hash of the password under a random key of this instance, so that no password is held. A user key serves every engine, so it is a secret as the password is.
/// Localized keys are not kept here. Instances are safe to use from several threads.
/// </remarks>
internal sealed class UsmKeyCache : IDisposable
{
	private const int DEFAULT_CAPACITY = 64;

	private readonly Lock _gate = new();

	private readonly Dictionary<(SnmpAuthProtocol Protocol, string Password), byte[]> _keys = [];

	// The entries from the oldest, which is the first to leave.
	private readonly Queue<(SnmpAuthProtocol Protocol, string Password)> _order = new();

	private readonly byte[] _fingerprintKey = RandomNumberGenerator.GetBytes(32);

	private readonly int _capacity;

	private bool _isDisposed;

	/// <summary>Initializes a cache of the given number of keys.</summary>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is not positive.</exception>
	public UsmKeyCache(int capacity = DEFAULT_CAPACITY)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
		_capacity = capacity;
	}

	/// <summary>Gives a copy of the user key of a password, which the caller clears.</summary>
	/// <exception cref="ArgumentException">The password has fewer than 8 characters.</exception>
	/// <exception cref="ObjectDisposedException">The cache is disposed.</exception>
	public byte[] GetUserKey(SnmpAuthProtocol protocol, ReadOnlySpan<byte> password)
	{
		(SnmpAuthProtocol, string) entry = (protocol, Convert.ToHexString(HMACSHA256.HashData(_fingerprintKey, password)));
		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_isDisposed, this);
			if (_keys.TryGetValue(entry, out byte[]? kept))
			{
				return [.. kept];
			}
		}

		// Derived outside the lock, so that one new password does not hold up the others.
		byte[] derived = UsmKeyLocalizer.DeriveUserKey(protocol, password);
		lock (_gate)
		{
			if (!_isDisposed && _keys.TryAdd(entry, [.. derived]))
			{
				_order.Enqueue(entry);
				if (_order.Count > _capacity && _keys.Remove(_order.Dequeue(), out byte[]? oldest))
				{
					CryptographicOperations.ZeroMemory(oldest);
				}
			}
		}

		return derived;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		lock (_gate)
		{
			_isDisposed = true;
			foreach (byte[] key in _keys.Values)
			{
				CryptographicOperations.ZeroMemory(key);
			}

			_keys.Clear();
			_order.Clear();
			CryptographicOperations.ZeroMemory(_fingerprintKey);
		}
	}
}
