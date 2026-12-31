// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Schema;

/// <summary>
/// The responses that are kept, bounded in number and in bytes.
/// </summary>
/// <remarks>
/// <para>
/// The references come from documents, so a sender could fill any cache without a bound. When a new response would pass
/// one, everything is dropped.
/// </para>
/// </remarks>
internal sealed class SchemaCache
{
	private const int MAX_ENTRIES = 64;
	private const long MAX_BYTES = 16L * 1024 * 1024;

	private readonly Lock _gate = new();
	private readonly Dictionary<string, CachedSchema> _entries = new(StringComparer.Ordinal);
	private long _bytes;

	/// <summary>Gets the kept response of an address.</summary>
	/// <param name="key">The address.</param>
	/// <returns>The response, or <see langword="null"/>.</returns>
	public CachedSchema? Find(string key)
	{
		lock (_gate)
		{
			return _entries.GetValueOrDefault(key);
		}
	}

	/// <summary>Forgets the response of an address.</summary>
	/// <param name="key">The address.</param>
	public void Remove(string key)
	{
		lock (_gate)
		{
			if (_entries.Remove(key, out CachedSchema? old))
			{
				_bytes -= old.Content.Length;
			}
		}
	}

	/// <summary>Keeps a response, unless it alone is larger than the cache.</summary>
	/// <param name="key">The address.</param>
	/// <param name="entry">The response.</param>
	public void Keep(string key, CachedSchema entry)
	{
		lock (_gate)
		{
			Remove(key);
			if (entry.Content.Length > MAX_BYTES)
			{
				return;
			}

			if (_entries.Count >= MAX_ENTRIES || _bytes + entry.Content.Length > MAX_BYTES)
			{
				_entries.Clear();
				_bytes = 0;
			}

			_entries.Add(key, entry);
			_bytes += entry.Content.Length;
		}
	}
}
