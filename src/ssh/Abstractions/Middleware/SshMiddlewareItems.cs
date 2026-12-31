// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ssh.Middleware;

/// <summary>
/// What the middleware of one connection carries from one stage to a later one.
/// </summary>
/// <remarks>
/// <para>
/// Every connection has its own, and all of its requests share it, so it is safe to use from several threads. The built-in
/// stages never read it. Secrets do not belong in it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshMiddlewareItems
{
	private readonly ConcurrentDictionary<object, object?> _items = new();

	/// <summary>Sets the value of a key, replacing an earlier one.</summary>
	/// <param name="key">The key; an object of the middleware's own keeps others away from it.</param>
	/// <param name="value">The value.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	public void Set(object key, object? value)
	{
		ArgumentNullException.ThrowIfNull(key);

		_items[key] = value;
	}

	/// <summary>Gets the value of a key.</summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The value, or <see langword="null"/> when there is none.</param>
	/// <returns><see langword="true"/> when the key has a value.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	public bool TryGetValue(object key, out object? value)
	{
		ArgumentNullException.ThrowIfNull(key);

		return _items.TryGetValue(key, out value);
	}

	/// <summary>Gets the value of a key, and makes it when there is none.</summary>
	/// <param name="key">The key.</param>
	/// <param name="factory">Makes the value from the key. Two threads can both run it; one value is kept.</param>
	/// <returns>The value that is kept.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public object? GetOrAdd(object key, Func<object, object?> factory)
	{
		ArgumentNullException.ThrowIfNull(key);
		ArgumentNullException.ThrowIfNull(factory);

		return _items.GetOrAdd(key, factory);
	}

	/// <summary>Removes the value of a key.</summary>
	/// <param name="key">The key.</param>
	/// <returns><see langword="true"/> when there was one.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	public bool Remove(object key)
	{
		ArgumentNullException.ThrowIfNull(key);

		return _items.TryRemove(key, out _);
	}
}
