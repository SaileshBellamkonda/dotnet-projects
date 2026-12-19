// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.Tokens;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// An <see cref="IUiSessionPersistence"/> in the memory of the test process, the reference of how an implementation
/// behaves; several stores that share one stand for several nodes.
/// </summary>
/// <param name="clock">The clock that decides when an entry has expired.</param>
internal sealed class MemoryUiSessionPersistence(TimeProvider clock) : IUiSessionPersistence
{
	private readonly ConcurrentDictionary<string, UiSessionSnapshot> _entries = new(StringComparer.Ordinal);

	/// <summary>Gets how many times <see cref="SaveAsync"/> was called, for tests that count the writes.</summary>
	public int SaveCount => Volatile.Read(ref _saves);

	/// <summary>Gets how many times <see cref="LoadAsync"/> was called.</summary>
	public int LoadCount => Volatile.Read(ref _loads);

	private int _saves;
	private int _loads;

	/// <inheritdoc/>
	public Task SaveAsync(UiSessionSnapshot snapshot, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		Interlocked.Increment(ref _saves);

		if (snapshot.ExpiresAt <= clock.GetUtcNow())
		{
			_entries.TryRemove(snapshot.Id, out _);
		}
		else
		{
			_entries[snapshot.Id] = snapshot;
		}

		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task<UiSessionSnapshot?> LoadAsync(string id, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(id);
		Interlocked.Increment(ref _loads);

		return Task.FromResult(_entries.TryGetValue(id, out UiSessionSnapshot? snapshot) && snapshot.ExpiresAt > clock.GetUtcNow() ? snapshot : null);
	}

	/// <inheritdoc/>
	public Task RemoveAsync(string id, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(id);
		_entries.TryRemove(id, out _);

		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> FindByProviderSessionAsync(string issuer, string providerSessionId, CancellationToken cancellationToken = default)
	{
		DateTimeOffset now = clock.GetUtcNow();
		string[] found =
		[
			.. _entries.Values
				.Where(snapshot => snapshot.ExpiresAt > now
					&& string.Equals(snapshot.ProviderIssuer, issuer, StringComparison.Ordinal)
					&& string.Equals(snapshot.ProviderSessionId, providerSessionId, StringComparison.Ordinal))
				.Select(static snapshot => snapshot.Id),
		];

		return Task.FromResult<IReadOnlyList<string>>(found);
	}
}
