// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Http.Internal;

/// <summary>Keeps the tokens of one process in memory.</summary>
internal sealed class InMemoryOAuth2TokenStore : IOAuth2TokenStore
{
	private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

	/// <inheritdoc />
	public ValueTask<OAuth2TokenState?> GetAsync(string key, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);
		return ValueTask.FromResult(_entries.TryGetValue(key, out Entry? entry) ? entry.State : null);
	}

	/// <inheritdoc />
	public async ValueTask<OAuth2TokenState> UpdateAsync(
		string key,
		Func<OAuth2TokenState?, CancellationToken, ValueTask<OAuth2TokenState>> update,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);
		ArgumentNullException.ThrowIfNull(update);

		Entry entry = _entries.GetOrAdd(key, static _ => new Entry());
		await entry.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			// Once the update returned, the state is kept whatever the caller's token says: the server may have spent the old refresh token
			OAuth2TokenState state = await update(entry.State, cancellationToken).ConfigureAwait(false);
			entry.State = state;
			return state;
		}
		finally
		{
			_ = entry.Gate.Release();
		}
	}

	// The gate has no wait handle unless one is asked for, so there is nothing to dispose.
	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A SemaphoreSlim without a wait handle holds nothing to release.")]
	private sealed class Entry
	{
		private volatile OAuth2TokenState? _state;

		public SemaphoreSlim Gate { get; } = new(1, 1);

		public OAuth2TokenState? State
		{
			get => _state;
			set => _state = value;
		}
	}
}
