// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

// Collections that are paged by limit and offset, where the count of the server shows a list that would be short, and reads that share one time limit.
public sealed partial class InventoryRestReaderTests
{
	[Theory]
	[InlineData("", "?limit=2&offset=0", "?limit=2&offset=1")]
	[InlineData("depth=1&role=a", "?depth=1&role=a&limit=2&offset=0", "?depth=1&role=a&limit=2&offset=1")]
	public async Task ReadAllByOffsetAsync_Pages_AsksByWhatWasRead(string query, string first, string second)
	{
		// Arrange: the server gives one item where two were asked for.
		using StubRestServer server = new(static number => number == 0 ? Counted(2, next: true, 1) : Counted(2, next: false, 2));
		using InventoryRestReader reader = new(Options(), server);

		// Act
		IReadOnlyList<JsonElement> items = await reader.ReadAllByOffsetAsync("api/things/", query, 2, ItemId, Ct);

		// Assert
		Assert.Equal([1, 2], Ids(items));
		Assert.Equal([first, second], server.Requests.Select(static request => request.Address.Query));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReadAllByOffsetAsync_ACountThatChanges_ReadsOnceMore(bool settles)
	{
		// Arrange: the count of the second page differs from the first one.
		using StubRestServer server = new(number => number switch
		{
			0 => Counted(2, next: true, 1),
			1 => Counted(3, next: false, 2),
			2 => Counted(2, next: true, 1),
			_ => Counted(settles ? 2 : 3, next: false, 2),
		});
		using InventoryRestReader reader = new(Options(), server);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => reader.ReadAllByOffsetAsync("api/things/", string.Empty, 2, ItemId, Ct));

		// Assert
		Assert.Equal(4, server.Requests.Count);
		Assert.Equal(settles ? null : typeof(InvalidDataException), failure?.GetType());
	}

	// An id that comes twice is one item, and an item without an id is one each.
	[Theory]
	[InlineData("{\"id\":1},{\"id\":1}", false)]
	[InlineData("{\"id\":1},{}", true)]
	public async Task ReadAllByOffsetAsync_FewerItemsThanCounted_Fails(string page, bool enough)
	{
		// Arrange
		using StubRestServer server = new(_ => StubRestServer.Json("{\"count\":2,\"next\":null,\"results\":[" + page + "]}"));
		using InventoryRestReader reader = new(Options(), server);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => reader.ReadAllByOffsetAsync("api/things/", string.Empty, 2, ItemId, Ct));

		// Assert
		Assert.Equal(enough ? null : typeof(InvalidDataException), failure?.GetType());
		Assert.Equal(enough ? 1 : 2, server.Requests.Count);
	}

	[Theory]
	[InlineData("api/things/?limit=2", "", 2)]
	[InlineData("api/things/", "", 0)]
	public async Task ReadAllByOffsetAsync_AWrongArgument_ThrowsBeforeAnyRequest(string path, string query, int pageSize)
	{
		// Arrange
		using StubRestServer server = new(static _ => StubRestServer.Page(string.Empty));
		using InventoryRestReader reader = new(Options(), server);

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(() => reader.ReadAllByOffsetAsync(path, query, pageSize, ItemId, Ct));
		Assert.Empty(server.Requests);
	}

	// Each read is within the limit on its own; the two together are not.
	[Theory]
	[InlineData(3, false)]
	[InlineData(2, true)]
	public async Task ReadWithinListTimeoutAsync_ReadsThatTogetherPassTheListTimeout_Fail(int minutes, bool finished)
	{
		// Arrange
		ManualTimeProvider clock = new();
		using StubRestServer server = new(_ => StubRestServer.Page("{\"id\":1}"), clock);
		using InventoryRestReader reader = new(Options(), server, clock);

		// Act
		Task<int> read = reader.ReadWithinListTimeoutAsync(
			async token =>
			{
				for (int number = 0; number < 2; number++)
				{
					clock.Advance(TimeSpan.FromMinutes(minutes));
					token.ThrowIfCancellationRequested();
					_ = await reader.ReadAllAsync(PATH, FollowNext, token);
				}

				return 2;
			},
			Ct);

		// Assert
		if (finished)
		{
			Assert.Equal(2, await read);
			return;
		}

		TimeoutException failure = await Assert.ThrowsAsync<TimeoutException>(() => read);
		Assert.Null(failure.InnerException);
	}

	[Fact]
	public async Task ReadWithinListTimeoutAsync_CancelledByTheCaller_IsCancelledAndNotTimedOut()
	{
		// Arrange
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		using StubRestServer server = new(static _ => StubRestServer.Page(string.Empty));
		using InventoryRestReader reader = new(Options(), server);

		// Act
		OperationCanceledException failure = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadWithinListTimeoutAsync(
			async token =>
			{
				await caller.CancelAsync();
				token.ThrowIfCancellationRequested();
				return 0;
			},
			caller.Token));

		// Assert
		Assert.Equal(caller.Token, failure.CancellationToken);
	}

	private static string? ItemId(JsonElement item) =>
		item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out JsonElement id) ? id.GetRawText() : null;

	private static HttpResponseMessage Counted(int count, bool next, int id) => StubRestServer.Json(string.Create(
		CultureInfo.InvariantCulture,
		$"{{\"count\":{count},\"next\":{(next ? "\"https://inventory.example/api/things/?offset=1\"" : "null")},\"results\":[{{\"id\":{id}}}]}}"));
}
