// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

// Collections that are paged by limit and offset, and reads of several collections within one time limit.
public sealed partial class InventoryRestReader
{
	/// <summary>Reads a collection that is paged by <c>limit</c> and <c>offset</c>, whole or not at all.</summary>
	/// <param name="relativePath">The path of the collection below the base address, without a query and without a leading slash.</param>
	/// <param name="query">The fields and filters that every request holds, without a leading question mark; may be empty.</param>
	/// <param name="pageSize">How many items one request asks for.</param>
	/// <param name="itemId">Gives what tells an item from the others, or <see langword="null"/> for an item that has nothing of the kind.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the items of all pages in order, an item that came twice included.</returns>
	/// <remarks>
	/// <para>
	/// By offset an item can be missed or come twice while the server changes. When the <c>count</c> of the answers changes between two pages, or fewer different items were read than it says, the
	/// collection is read once more, and the call fails when that does not agree either. Both attempts are within one <see cref="InventoryRestOptions.ListTimeout"/>.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="relativePath"/>, <paramref name="query"/> or <paramref name="itemId"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown, before any request, when <paramref name="relativePath"/> has a query or is refused by <see cref="ReadAllAsync"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="pageSize"/> is less than 1.</exception>
	/// <exception cref="InventoryAuthenticationException">Thrown when the server refuses the credential.</exception>
	/// <exception cref="HttpRequestException">Thrown when a request fails otherwise.</exception>
	/// <exception cref="InvalidDataException">Thrown as by <see cref="ReadAllAsync"/>, and when the collection changed while it was read.</exception>
	/// <exception cref="TimeoutException">Thrown when a request or the listing takes too long.</exception>
	public Task<IReadOnlyList<JsonElement>> ReadAllByOffsetAsync(
		string relativePath, string query, int pageSize, Func<JsonElement, string?> itemId, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(relativePath);
		ArgumentNullException.ThrowIfNull(query);
		ArgumentNullException.ThrowIfNull(itemId);
		ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
		if (relativePath.Contains('?', StringComparison.Ordinal))
		{
			throw new ArgumentException("The path of a collection that is paged by offset has no query of its own.", nameof(relativePath));
		}

		string common = query.Length == 0 ? query : query + "&";
		string PageQuery(long offset) => string.Create(CultureInfo.InvariantCulture, $"{common}limit={pageSize}&offset={offset}");

		return ReadWithinListTimeoutAsync(
			async token => await TryReadByOffsetAsync(relativePath, PageQuery, itemId, token).ConfigureAwait(false)
				?? await TryReadByOffsetAsync(relativePath, PageQuery, itemId, token).ConfigureAwait(false)
				?? throw new InvalidDataException("A collection of the inventory server changed while it was read, so the list would be short."),
			cancellationToken);
	}

	/// <summary>Holds several reads, such as those of the collections of one listing, to one <see cref="InventoryRestOptions.ListTimeout"/>.</summary>
	/// <typeparam name="TResult">What the reads give.</typeparam>
	/// <param name="read">The reads. They observe the token they are given.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what <paramref name="read"/> gives.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="read"/> is <see langword="null"/>.</exception>
	/// <exception cref="TimeoutException">Thrown when the reads take too long together.</exception>
	public async Task<TResult> ReadWithinListTimeoutAsync<TResult>(Func<CancellationToken, Task<TResult>> read, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(read);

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
				throw new TimeoutException("The inventory server did not list in time.");
			}

			throw;
		}
	}

	// Null when what was read does not agree with the count of the server.
	private async Task<IReadOnlyList<JsonElement>?> TryReadByOffsetAsync(
		string path, Func<long, string> pageQuery, Func<JsonElement, string?> itemId, CancellationToken cancellationToken)
	{
		// The offset follows what was read, so a server that gives fewer items than asked for loses none.
		long offset = 0;
		long? expected = null;
		bool changed = false;

		IReadOnlyList<JsonElement> items = await ReadAllAsync(
			path + "?" + pageQuery(offset),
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

				return page.NextLinkQuery is null ? null : pageQuery(offset);
			},
			cancellationToken).ConfigureAwait(false);

		HashSet<string> ids = new(StringComparer.Ordinal);
		return changed || items.Count(item => itemId(item) is not { } id || ids.Add(id)) < expected ? null : items;
	}
}
