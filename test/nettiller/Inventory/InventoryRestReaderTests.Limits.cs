// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

// The size and entry limits, and answers that would leave a list short without saying so.
public sealed partial class InventoryRestReaderTests
{
	private const int LIMIT = 64 * 1024;

	private static byte[] PageOfLength(int length)
	{
		const string HEAD = "{\"next\":null,\"results\":[\"";
		const string TAIL = "\"]}";
		return Encoding.UTF8.GetBytes(HEAD + new string('a', length - HEAD.Length - TAIL.Length) + TAIL);
	}

	// The length of a body is what is read, not what a header says, and reading stops soon after the limit.
	[Theory]
	[InlineData(null)]
	[InlineData(10L)]
	public async Task ReadAllAsync_OfABodyOverTheSizeLimit_FailsWithoutReadingItAll(long? statedLength)
	{
		// Arrange
		InventoryRestOptions options = Options();
		options.MaxResponseBytes = LIMIT;
		using MeteredContent content = new(PageOfLength(4 * 1024 * 1024));
		content.Headers.ContentLength = statedLength;
		using StubRestServer server = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
		using InventoryRestReader reader = new(options, server);

		// Act and Assert
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));
		Assert.InRange(content.Taken, 0, LIMIT + (128 * 1024));
	}

	[Fact]
	public async Task ReadAllAsync_OfABodyOfExactlyTheSizeLimit_Reads()
	{
		// Arrange
		InventoryRestOptions options = Options();
		options.MaxResponseBytes = LIMIT;
		using MeteredContent content = new(PageOfLength(LIMIT));
		using StubRestServer server = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
		using InventoryRestReader reader = new(options, server);

		// Act
		IReadOnlyList<JsonElement> items = await reader.ReadAllAsync(PATH, FollowNext, Ct);

		// Assert
		_ = Assert.Single(items);
	}

	[Theory]
	[InlineData(4, true)]
	[InlineData(3, false)]
	public async Task ReadAllAsync_OfMoreItemsThanTheEntryLimit_Fails(int limit, bool reads)
	{
		// Arrange: two pages of two items.
		InventoryRestOptions options = Options();
		options.MaxEntries = limit;
		using StubRestServer server = new(static number => StubRestServer.Page(
			"{\"id\":1},{\"id\":2}",
			number == 0 ? "https://inventory.example/api/things/?offset=2" : null));
		using InventoryRestReader reader = new(options, server);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => reader.ReadAllAsync(PATH, FollowNext, Ct));

		// Assert
		if (reads)
		{
			Assert.Null(failure);
		}
		else
		{
			_ = Assert.IsType<InvalidDataException>(failure);
		}
	}

	// Every item is kept until the listing is done. Few items of the largest size per answer pass both other limits and fill the memory, so the answers of a collection are limited together.
	[Theory]
	[InlineData(0, true)]
	[InlineData(-1, false)]
	public async Task ReadAllAsync_OfAnswersThatTogetherPassTheListingLimit_Fails(int spare, bool reads)
	{
		// Arrange: two pages, and a limit of exactly their bytes or one less.
		const string NEXT = "https://inventory.example/api/things/?offset=1";
		string item = "{\"id\":1,\"note\":\"" + new string('a', 1024) + "\"}";
		using HttpResponseMessage first = StubRestServer.Page(item, NEXT);
		using HttpResponseMessage last = StubRestServer.Page(item);
		InventoryRestOptions options = Options();
		options.MaxListingBytes = first.Content.Headers.ContentLength!.Value + last.Content.Headers.ContentLength!.Value + spare;
		using StubRestServer server = new(static number => StubRestServer.Page(
			"{\"id\":1,\"note\":\"" + new string('a', 1024) + "\"}", number == 0 ? NEXT : null));
		using InventoryRestReader reader = new(options, server);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => reader.ReadAllAsync(PATH, FollowNext, Ct));

		// Assert
		if (reads)
		{
			Assert.Null(failure);
		}
		else
		{
			_ = Assert.IsType<InvalidDataException>(failure);
		}
	}

	[Fact]
	public void Constructor_OfAListingLimitBelowOneByte_Throws()
	{
		InventoryRestOptions options = Options();
		options.MaxListingBytes = 0;

		_ = Assert.Throws<ArgumentOutOfRangeException>(() => new InventoryRestReader(options));
	}

	// Only the query of a next link is used, so a link without one would ask for the first page again and again until the entry limit ends it.
	[Theory]
	[InlineData("https://inventory.example/api/things/")]
	[InlineData("https://inventory.example/api/things/?")]
	[InlineData("https://inventory.example/api/things/#secret-fragment")]
	[InlineData("secret-page")]
	[InlineData("")]
	public async Task ReadAllAsync_OfANextLinkWithoutAQuery_FailsWithoutAskingAgain(string next)
	{
		// Arrange
		InventoryRestOptions options = Options();
		options.MaxEntries = 50;
		using StubRestServer server = new(_ => StubRestServer.Page("{\"id\":1}", next));
		using InventoryRestReader reader = new(options, server);

		// Act
		InvalidDataException failure = await Assert.ThrowsAsync<InvalidDataException>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));

		// Assert
		_ = Assert.Single(server.Requests);
		Assert.DoesNotContain("secret", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("inventory.example", failure.Message, StringComparison.Ordinal);
	}

	// The room that is left is checked before the items of a page are turned into a list, which is what costs memory. The page is read once before the measurement, so that the buffers of the parser are already rented.
	[Fact]
	public void ReadPage_OfMoreItemsThanThereIsRoomFor_RefusesThemBeforeTheyAreKept()
	{
		// Arrange
		byte[] body = Encoding.UTF8.GetBytes("{\"next\":null,\"results\":[" + string.Join(',', Enumerable.Repeat("0", 500_000)) + "]}");
		_ = Record.Exception(() => InventoryRestReader.ReadPage(body, 10));

		// Act
		long before = GC.GetAllocatedBytesForCurrentThread();
		Exception? failure = Record.Exception(() => InventoryRestReader.ReadPage(body, 10));
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		// Assert: keeping half a million items takes more than eight million bytes.
		_ = Assert.IsType<InvalidDataException>(failure);
		Assert.InRange(allocated, 0, 1_000_000);
	}

	// An item that is kept must not keep its page: else one tiny item on each of many large pages holds them all in memory.
	[Fact]
	public void ReadPage_ItemsThatAreKept_DoNotKeepThePage()
	{
		// Arrange: a page of 32 MiB, nearly all of it outside the items.
		byte[] body = Encoding.UTF8.GetBytes("{\"next\":null,\"padding\":\"" + new string('a', 32 * 1024 * 1024) + "\",\"results\":[{\"id\":1}]}");
		// The parser keeps the buffers it rented, so it has read the page once before anything is measured.
		_ = ItemsOf(body);
		long before = GC.GetTotalMemory(forceFullCollection: true);

		// Act
		IReadOnlyList<JsonElement> items = ItemsOf(body);
		long kept = GC.GetTotalMemory(forceFullCollection: true) - before;

		// Assert: the margin takes what tests that run beside this one hold.
		Assert.Equal(1, items[0].GetProperty("id").GetInt32());
		Assert.InRange(kept, long.MinValue, 16 * 1024 * 1024);
		GC.KeepAlive(body);
	}

	// Not inlined, so that nothing of the page but the items is still referenced by the caller.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static IReadOnlyList<JsonElement> ItemsOf(byte[] body) => InventoryRestReader.ReadPage(body, 10).Items;

	// Without a limit of this kind a server that always names a next page would be asked for ever.
	[Fact]
	public async Task ReadAllAsync_OfAServerThatNeverEnds_FailsAtTheEntryLimit()
	{
		// Arrange
		InventoryRestOptions options = Options();
		options.MaxEntries = 5;
		using StubRestServer server = new(static _ => StubRestServer.Page("{\"id\":1}", "https://inventory.example/api/things/?limit=2"));
		using InventoryRestReader reader = new(options, server);

		// Act and Assert
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));
		Assert.InRange(server.Requests.Count, 1, 6);
	}

	// An empty page that names another page would be asked for ever without the entry limit counting anything.
	[Fact]
	public async Task ReadAllAsync_OfAnEmptyPageThatNamesAnother_Fails()
	{
		// Arrange
		using StubRestServer server = new(static number => number < 50
			? StubRestServer.Page(string.Empty, "https://inventory.example/api/things/?limit=2")
			: StubRestServer.Page(string.Empty));
		using InventoryRestReader reader = new(Options(), server);

		// Act and Assert
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));
		_ = Assert.Single(server.Requests);
	}

	// An answer without a list of results must not read as a collection without items.
	[Theory]
	[InlineData("")]
	[InlineData("not json")]
	[InlineData("<html><body>Sign in</body></html>")]
	[InlineData("null")]
	[InlineData("[]")]
	[InlineData("{}")]
	[InlineData("{\"results\":null}")]
	[InlineData("{\"results\":{}}")]
	[InlineData("{\"Results\":[]}")]
	[InlineData("{\"results\":[{\"id\":1}]")]
	[InlineData("{\"results\":[]} trailing")]
	[InlineData("{\"next\":5,\"results\":[{\"id\":1}]}")]
	public async Task ReadAllAsync_OfAnAnswerThatIsNotAPage_Fails(string body)
	{
		// Arrange
		using StubRestServer server = new(_ => StubRestServer.Json(body));
		using InventoryRestReader reader = new(Options(), server);

		// Act and Assert
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));
	}

	[Fact]
	public async Task ReadAllAsync_OfJsonNestedTooDeeply_Fails()
	{
		// Arrange
		string deep = new string('[', 10_000) + new string(']', 10_000);
		using StubRestServer server = new(_ => StubRestServer.Page(deep));
		using InventoryRestReader reader = new(Options(), server);

		// Act and Assert
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));
	}

	// The first page is good. The caller gets none of it, because the list would be short.
	[Theory]
	[InlineData("status", typeof(HttpRequestException))]
	[InlineData("body", typeof(InvalidDataException))]
	[InlineData("connection", typeof(HttpRequestException))]
	public async Task ReadAllAsync_WithAFailingSecondPage_GivesNothing(string failure, Type expected)
	{
		// Arrange
		using StubRestServer server = new(number => (number, failure) switch
		{
			(0, _) => StubRestServer.Page("{\"id\":1}", "https://inventory.example/api/things/?offset=1"),
			(_, "status") => StubRestServer.Json("{}", HttpStatusCode.InternalServerError),
			(_, "body") => StubRestServer.Json("{\"results\":[{\"id\":"),
			_ => throw new HttpRequestException("The connection was reset."),
		});
		using InventoryRestReader reader = new(Options(), server);

		// Act
		Exception exception = await Assert.ThrowsAnyAsync<Exception>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));

		// Assert
		Assert.IsType(expected, exception);
		Assert.Equal(2, server.Requests.Count);
	}
}
