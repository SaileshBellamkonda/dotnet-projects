// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Reads every item of a collection of a NetBox server, or fails.
/// </summary>
/// <remarks>
/// <para>
/// A collection is paged by the id cursor, <c>start=&lt;pk&gt;</c>, which neither skips nor repeats an item while the server changes. A server before 4.6 does not know the
/// parameter and one may ignore it: an answer that holds a <c>count</c>, or an id below the cursor or not above the one before it, shows that. The collection is then read
/// again from the beginning by <c>limit</c> and <c>offset</c>.
/// </para>
/// <para>
/// By offset an item can be missed or come twice while the server changes. When the <c>count</c> changes between two pages, or fewer items were read than it says, the collection
/// is read once more, and the listing fails when that does not agree either.
/// </para>
/// <para>
/// Every request is built here. Of the <c>next</c> link of an answer only its presence is used.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed class NetBoxCollectionReader : IDisposable
{
	private const string BEARER_TOKEN_PREFIX = "nbt_";

	private readonly InventoryRestReader _reader;

	private readonly int _pageSize;

	private readonly TimeProvider _time;

	private readonly TimeSpan _listTimeout;

	internal NetBoxCollectionReader(NetBoxConnectionOptions options, HttpMessageHandler? handler, TimeProvider? timeProvider)
	{
		_pageSize = options.PageSize;
		_time = timeProvider ?? TimeProvider.System;
		_listTimeout = options.ListTimeout;
		_reader = new InventoryRestReader(
			new InventoryRestOptions
			{
				BaseAddress = options.BaseAddress,
				AllowInsecureHttp = options.AllowInsecureHttp,
				AuthorizationProvider = AuthorizationOf(options),
				MaxResponseBytes = options.MaxResponseBytes,
				MaxEntries = options.MaxEntries,
				RequestTimeout = options.Timeout,
				ListTimeout = options.ListTimeout,
			},
			handler,
			timeProvider);
	}

	/// <inheritdoc/>
	public void Dispose() => _reader.Dispose();

	// The path is relative to the server and has no query of its own; the query holds the fields and filters and is not empty.
	internal async Task<IReadOnlyList<JsonElement>> ReadAllAsync(string path, string query, CancellationToken cancellationToken) =>
		await ReadByCursorAsync(path, query, cancellationToken).ConfigureAwait(false)
		?? await ReadByOffsetAsync(path, query, cancellationToken).ConfigureAwait(false);

	// The shared reader holds each collection to ListTimeout; a listing that reads more than one is held to it as a whole here.
	internal async Task<TListing> ReadWithinListTimeoutAsync<TListing>(Func<CancellationToken, Task<TListing>> read, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = new(_listTimeout, _time);
		using CancellationTokenSource listing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
		try
		{
			return await read(listing.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The caller's cancellation carries the caller's token.
			cancellationToken.ThrowIfCancellationRequested();
			if (limit.IsCancellationRequested)
			{
				throw new TimeoutException("The NetBox server did not list in time.");
			}

			throw;
		}
	}

	private static Func<CancellationToken, ValueTask<string>> AuthorizationOf(NetBoxConnectionOptions options)
	{
		if (options.TokenProvider is { } provider)
		{
			return async cancellationToken => HeaderOf(await provider(cancellationToken).ConfigureAwait(false));
		}

		string header = HeaderOf(options.Token);
		return _ => new ValueTask<string>(header);
	}

	// No token gives no value, which the reader refuses, rather than a scheme with nothing after it.
	private static string HeaderOf(string? token) =>
		string.IsNullOrWhiteSpace(token)
			? string.Empty
			: (token.StartsWith(BEARER_TOKEN_PREFIX, StringComparison.Ordinal) ? "Bearer " : "Token ") + token;

	// An id that can be followed by another one, or nothing.
	internal static long? IdOf(JsonElement item) =>
		item.ValueKind == JsonValueKind.Object
		&& item.TryGetProperty("id", out JsonElement member)
		&& member.ValueKind == JsonValueKind.Number
		&& member.TryGetInt64(out long id)
		&& id is >= 0 and < long.MaxValue
			? id
			: null;

	private string PageQuery(string query, string cursor, long value) =>
		string.Create(CultureInfo.InvariantCulture, $"{query}&limit={_pageSize}&{cursor}={value}");

	// Null when the server does not take the cursor.
	private async Task<IReadOnlyList<JsonElement>?> ReadByCursorAsync(string path, string query, CancellationToken cancellationToken)
	{
		long start = 0;
		bool taken = true;

		IReadOnlyList<JsonElement> items = await _reader.ReadAllAsync(
			path + "?" + PageQuery(query, "start", start),
			page =>
			{
				// A cursor page is answered without a count.
				if (page.Root.TryGetProperty("count", out JsonElement count) && count.ValueKind != JsonValueKind.Null)
				{
					taken = false;
					return null;
				}

				// The lowest id that the next item may have: the ids go up, from the cursor on.
				long next = start;
				foreach (JsonElement item in page.Items)
				{
					if (IdOf(item) is not { } id)
					{
						continue;
					}

					if (id < next)
					{
						taken = false;
						return null;
					}

					next = id + 1;
				}

				if (page.NextLinkQuery is null)
				{
					return null;
				}

				start = next > start ? next : throw new InvalidDataException("A page of the inventory server holds no id to continue from, and names another page.");
				return PageQuery(query, "start", start);
			},
			cancellationToken).ConfigureAwait(false);

		return taken ? items : null;
	}

	// The items with different ids, and every item that has none.
	private static int DistinctItems(IReadOnlyList<JsonElement> items)
	{
		HashSet<long> ids = [];
		return items.Count(item => IdOf(item) is not { } id || ids.Add(id));
	}

	private async Task<IReadOnlyList<JsonElement>> ReadByOffsetAsync(string path, string query, CancellationToken cancellationToken) =>
		await TryReadByOffsetAsync(path, query, cancellationToken).ConfigureAwait(false)
		?? await TryReadByOffsetAsync(path, query, cancellationToken).ConfigureAwait(false)
		?? throw new InvalidDataException("A collection of the inventory server changed while it was read, so the list would be short.");

	// Null when what was read does not agree with the count of the server.
	private async Task<IReadOnlyList<JsonElement>?> TryReadByOffsetAsync(string path, string query, CancellationToken cancellationToken)
	{
		// The offset follows what was read, so a server that gives fewer items than asked for loses none.
		long offset = 0;
		long? expected = null;
		bool changed = false;

		IReadOnlyList<JsonElement> items = await _reader.ReadAllAsync(
			path + "?" + PageQuery(query, "offset", offset),
			page =>
			{
				offset += page.Items.Count;
				if (page.Root.TryGetProperty("count", out JsonElement member) && member.ValueKind == JsonValueKind.Number && member.TryGetInt64(out long count))
				{
					if (expected is { } first && first != count)
					{
						changed = true;
						return null;
					}

					expected = count;
				}

				return page.NextLinkQuery is null ? null : PageQuery(query, "offset", offset);
			},
			cancellationToken).ConfigureAwait(false);

		return changed || DistinctItems(items) < expected ? null : items;
	}
}
