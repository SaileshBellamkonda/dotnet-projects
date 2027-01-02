// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>
/// Keeps results in memory for one viewer. Register it as scoped, so that a circuit or tab has its own; it is cleared
/// when the viewer changes or has to sign in again, and nothing of it is written anywhere.
/// </summary>
public sealed class ViewerResultCache
{
	/// <summary>The largest number of results kept.</summary>
	public const int CAPACITY = 100;

	private readonly TimeProvider _timeProvider;
	private readonly Lock _gate = new();
	private readonly OrderedDictionary<string, (DataResult Result, DateTimeOffset Expires)> _entries = new(StringComparer.Ordinal);
	private string? _viewer;

	/// <summary>Initializes a new instance of the <see cref="ViewerResultCache"/> class.</summary>
	/// <param name="timeProvider">The clock.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="timeProvider"/> is <see langword="null"/>.</exception>
	public ViewerResultCache(TimeProvider timeProvider)
	{
		ArgumentNullException.ThrowIfNull(timeProvider);
		_timeProvider = timeProvider;
	}

	/// <summary>Says who is looking. Call it at the start and on every change of the sign-in.</summary>
	/// <param name="viewer">A text that tells users apart, or <see langword="null"/> for nobody, who gets nothing kept.</param>
	public void SetViewer(string? viewer)
	{
		lock (_gate)
		{
			if (!string.Equals(_viewer, viewer, StringComparison.Ordinal))
			{
				_entries.Clear();
				_viewer = viewer;
			}
		}
	}

	/// <summary>Gets a kept result that has not expired.</summary>
	/// <param name="key">The key of the planned query.</param>
	/// <param name="result">The result.</param>
	/// <returns>Whether there is one.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	public bool TryGet(string key, [NotNullWhen(true)] out DataResult? result)
	{
		ArgumentNullException.ThrowIfNull(key);

		lock (_gate)
		{
			if (_entries.TryGetValue(key, out (DataResult Result, DateTimeOffset Expires) entry) && entry.Expires > _timeProvider.GetUtcNow())
			{
				result = entry.Result;

				return true;
			}
		}

		result = null;

		return false;
	}

	/// <summary>Keeps a successful result. A result that requires a sign-in clears the cache; other failures are not kept.</summary>
	/// <param name="key">The key of the planned query.</param>
	/// <param name="result">The result.</param>
	/// <param name="lifetime">How long it may be shown.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> or <paramref name="result"/> is <see langword="null"/>.</exception>
	public void Set(string key, DataResult result, TimeSpan lifetime)
	{
		ArgumentNullException.ThrowIfNull(key);
		ArgumentNullException.ThrowIfNull(result);

		lock (_gate)
		{
			if (result.Status == DataStatus.SignInRequired)
			{
				_entries.Clear();
			}

			_entries.Remove(key);

			if (_viewer is null || result.Status != DataStatus.Ok)
			{
				return;
			}

			while (_entries.Count >= CAPACITY)
			{
				_entries.RemoveAt(0);
			}

			_entries.Add(key, (result, _timeProvider.GetUtcNow() + lifetime));
		}
	}

	/// <summary>Forgets every result.</summary>
	public void Clear()
	{
		lock (_gate)
		{
			_entries.Clear();
		}
	}
}
