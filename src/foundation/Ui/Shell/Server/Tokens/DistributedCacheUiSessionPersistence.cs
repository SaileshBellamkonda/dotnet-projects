// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ui.Shell.Server.Tokens;

/// <summary>
/// Keeps the sign-ins in an <see cref="IDistributedCache"/>, encrypted with the data-protection key ring of the host.
/// </summary>
/// <param name="cache">The cache; shared by the nodes for sign-ins to be shared.</param>
/// <param name="dataProtection">Gives the protector that encrypts the entries.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
/// <remarks>
/// <para>
/// An entry is <c>goldbull-ui-session:{id}</c>: the snapshot as JSON, protected with the purpose
/// <c>GoldBull.Ui.Shell.Server.Sessions</c>, because it holds a refresh token. Its absolute expiration is the
/// <see cref="UiSessionSnapshot.ExpiresAt"/> of the latest save, so the cache forgets a sign-in on its own. A value that
/// cannot be unprotected or read, because the key ring rotated away or the format changed, is logged and loads as
/// <see langword="null"/>.
/// </para>
/// <para>
/// A cache has no scan, so <c>goldbull-ui-session-provider:{SHA-256 of issuer, NUL and sid}</c> lists the identifiers of the
/// sign-ins of one provider session and when each expires (JSON, nothing secret, not protected). The entry expires with the latest of them. The list is read, changed and written back
/// without a lock, so two sign-ins of one provider session created at the same instant can lose one identifier; that
/// sign-in is then not ended by a front-channel sign-out and ends by its own timeout.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed partial class DistributedCacheUiSessionPersistence(
	IDistributedCache cache,
	IDataProtectionProvider dataProtection,
	TimeProvider timeProvider,
	ILogger<DistributedCacheUiSessionPersistence> logger) : IUiSessionPersistence
{
	/// <summary>The purpose of the protector that encrypts the entries.</summary>
	public const string PROTECTOR_PURPOSE = "GoldBull.Ui.Shell.Server.Sessions";

	private const string ENTRY_PREFIX = "goldbull-ui-session:";
	private const string INDEX_PREFIX = "goldbull-ui-session-provider:";

	private readonly IDataProtector _protector = dataProtection.CreateProtector(PROTECTOR_PURPOSE);

	/// <inheritdoc/>
	public async Task SaveAsync(UiSessionSnapshot snapshot, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		if (snapshot.ExpiresAt <= timeProvider.GetUtcNow())
		{
			await RemoveAsync(snapshot.Id, cancellationToken).ConfigureAwait(false);
			return;
		}

		byte[] value = _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(snapshot, UiSessionSnapshotJsonContext.Default.UiSessionSnapshot));
		await cache.SetAsync(ENTRY_PREFIX + snapshot.Id, value, ExpiringAt(snapshot.ExpiresAt), cancellationToken).ConfigureAwait(false);

		if (snapshot.ProviderIssuer is not null && snapshot.ProviderSessionId is not null)
		{
			await AddToIndexAsync(IndexKey(snapshot.ProviderIssuer, snapshot.ProviderSessionId), snapshot, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async Task<UiSessionSnapshot?> LoadAsync(string id, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(id);

		byte[]? stored = await cache.GetAsync(ENTRY_PREFIX + id, cancellationToken).ConfigureAwait(false);

		if (stored is null)
		{
			return null;
		}

		UiSessionSnapshot? snapshot = Read(id, stored);

		return snapshot is not null && snapshot.ExpiresAt > timeProvider.GetUtcNow() ? snapshot : null;
	}

	/// <inheritdoc/>
	public async Task RemoveAsync(string id, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(id);

		// What names the index entry is inside the snapshot.
		byte[]? stored = await cache.GetAsync(ENTRY_PREFIX + id, cancellationToken).ConfigureAwait(false);
		UiSessionSnapshot? snapshot = stored is null ? null : Read(id, stored);

		await cache.RemoveAsync(ENTRY_PREFIX + id, cancellationToken).ConfigureAwait(false);

		if (snapshot?.ProviderIssuer is { } issuer && snapshot.ProviderSessionId is { } providerSessionId)
		{
			await ChangeIndexAsync(IndexKey(issuer, providerSessionId), ids => ids.Remove(id), cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<string>> FindByProviderSessionAsync(string issuer, string providerSessionId, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(issuer);
		ArgumentNullException.ThrowIfNull(providerSessionId);

		string key = IndexKey(issuer, providerSessionId);
		List<string> alive = [];
		List<string> stale = [];

		// Not knowing the sign-ins differs from there being none: the caller must not take a sign-out for complete.
		Dictionary<string, DateTimeOffset> index = await ReadIndexAsync(key, cancellationToken).ConfigureAwait(false)
			?? throw new InvalidDataException("The index of the provider session cannot be read.");

		foreach (string id in index.Keys)
		{
			UiSessionSnapshot? snapshot = await LoadAsync(id, cancellationToken).ConfigureAwait(false);

			if (snapshot is not null
				&& string.Equals(snapshot.ProviderIssuer, issuer, StringComparison.Ordinal)
				&& string.Equals(snapshot.ProviderSessionId, providerSessionId, StringComparison.Ordinal))
			{
				alive.Add(id);
			}
			else
			{
				stale.Add(id);
			}
		}

		if (stale.Count > 0)
		{
			await ChangeIndexAsync(
				key,
				ids =>
				{
					foreach (string id in stale)
					{
						ids.Remove(id);
					}
				},
				cancellationToken).ConfigureAwait(false);
		}

		return alive;
	}

	private static DistributedCacheEntryOptions ExpiringAt(DateTimeOffset expiresAt) => new() { AbsoluteExpiration = expiresAt };

	private static string IndexKey(string issuer, string providerSessionId)
		=> INDEX_PREFIX + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{issuer}\0{providerSessionId}")));

	private Task AddToIndexAsync(string key, UiSessionSnapshot snapshot, CancellationToken cancellationToken)
		=> ChangeIndexAsync(key, ids => ids[snapshot.Id] = snapshot.ExpiresAt, cancellationToken);

	// Each identifier carries the expiry of its sign-in, so that the entry lives as long as the longest one; with none left it is removed.
	private async Task ChangeIndexAsync(string key, Action<Dictionary<string, DateTimeOffset>> change, CancellationToken cancellationToken)
	{
		Dictionary<string, DateTimeOffset> ids = await ReadIndexAsync(key, cancellationToken).ConfigureAwait(false) ?? new(StringComparer.Ordinal);
		change(ids);
		DateTimeOffset now = timeProvider.GetUtcNow();

		foreach (string expired in ids.Where(pair => pair.Value <= now).Select(static pair => pair.Key).ToArray())
		{
			ids.Remove(expired);
		}

		if (ids.Count == 0)
		{
			await cache.RemoveAsync(key, cancellationToken).ConfigureAwait(false);
			return;
		}

		byte[] value = JsonSerializer.SerializeToUtf8Bytes(ids, UiSessionSnapshotJsonContext.Default.DictionaryStringDateTimeOffset);
		await cache.SetAsync(key, value, ExpiringAt(ids.Values.Max()), cancellationToken).ConfigureAwait(false);
	}

	// Null when the stored value cannot be read; a save then writes a new index over it.
	private async Task<Dictionary<string, DateTimeOffset>?> ReadIndexAsync(string key, CancellationToken cancellationToken)
	{
		byte[]? stored = await cache.GetAsync(key, cancellationToken).ConfigureAwait(false);

		if (stored is null)
		{
			return new(StringComparer.Ordinal);
		}

		try
		{
			return JsonSerializer.Deserialize(stored, UiSessionSnapshotJsonContext.Default.DictionaryStringDateTimeOffset);
		}
		catch (JsonException exception)
		{
			LogUnreadable(logger, exception);
			return null;
		}
	}

	private UiSessionSnapshot? Read(string id, byte[] stored)
	{
		try
		{
			return JsonSerializer.Deserialize(_protector.Unprotect(stored), UiSessionSnapshotJsonContext.Default.UiSessionSnapshot);
		}
		catch (Exception exception) when (exception is CryptographicException or JsonException or ArgumentException)
		{
			LogUnreadable(logger, exception);
			return null;
		}
	}

	[LoggerMessage(LogLevel.Warning, "A stored sign-in cannot be read, perhaps because the data-protection key ring changed; it is treated as not found.")]
	private static partial void LogUnreadable(ILogger logger, Exception exception);
}
