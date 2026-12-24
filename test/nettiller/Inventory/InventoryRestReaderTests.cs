// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Tests of <see cref="InventoryRestReader"/> over a server that exists only in memory: paging and what it hands to its caller. The other parts of this class
/// cover where the credential goes, the limits, and retries and time.
/// </summary>
/// <remarks>
/// The answers have the shape of a page of the Django REST framework, which NetBox and Nautobot use: <c>count</c>, <c>next</c>, <c>previous</c> and
/// <c>results</c>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class InventoryRestReaderTests
{
	private const string BASE = "https://inventory.example/";

	private const string PATH = "api/things/?limit=2";

	private const string FIRST = "https://inventory.example/api/things/?limit=2";

	private const string TOKEN = "zq9-Secret-Token";

	private const string AUTHORIZATION = "Token " + TOKEN;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static InventoryRestOptions Options(string baseAddress = BASE) => new()
	{
		BaseAddress = new Uri(baseAddress),
		AuthorizationProvider = static _ => ValueTask.FromResult(AUTHORIZATION),
	};

	private static string? FollowNext(InventoryRestPage page) => page.NextLinkQuery;

	private static int[] Ids(IReadOnlyList<JsonElement> items) => [.. items.Select(static item => item.GetProperty("id").GetInt32())];

	[Fact]
	public async Task ReadAllAsync_OfTwoPages_ReturnsEveryItemInOrder()
	{
		// Arrange
		using StubRestServer server = new(static number => number == 0
			? StubRestServer.Page("{\"id\":1},{\"id\":2}", "https://inventory.example/api/things/?limit=2&offset=2")
			: StubRestServer.Page("{\"id\":3}"));
		using InventoryRestReader reader = new(Options(), server);

		// Act
		IReadOnlyList<JsonElement> items = await reader.ReadAllAsync(PATH, FollowNext, Ct);

		// Assert
		Assert.Equal([1, 2, 3], Ids(items));
		Assert.Equal([FIRST, FIRST + "&offset=2"], server.Requests.Select(static request => request.Address.AbsoluteUri));
		Assert.All(server.Requests, static request =>
		{
			Assert.Equal(HttpMethod.Get, request.Method);
			Assert.Equal(AUTHORIZATION, request.Authorization);
			Assert.Contains("application/json", request.Accept, StringComparison.Ordinal);
		});
	}

	[Theory]
	[InlineData("https://inventory.example:8443/netbox")]
	[InlineData("https://inventory.example:8443/netbox/")]
	public async Task ReadAllAsync_UnderABaseAddressWithAPath_KeepsThatPath(string baseAddress)
	{
		// Arrange
		using StubRestServer server = new(static _ => StubRestServer.Page("{\"id\":1}"));
		using InventoryRestReader reader = new(Options(baseAddress), server);

		// Act
		_ = await reader.ReadAllAsync(PATH, FollowNext, Ct);

		// Assert
		Assert.Equal("https://inventory.example:8443/netbox/api/things/?limit=2", Assert.Single(server.Requests).Address.AbsoluteUri);
	}

	// What a source does that pages by the id of the last item: the query it gives takes the place of the first one, with or without a question mark.
	[Theory]
	[InlineData("limit=2&start=8")]
	[InlineData("?limit=2&start=8")]
	public async Task ReadAllAsync_WithAQueryOfTheCaller_ReplacesTheQueryOfTheFirstPath(string query)
	{
		// Arrange
		using StubRestServer server = new(static number => StubRestServer.Page(number == 0 ? "{\"id\":7}" : "{\"id\":8}"));
		using InventoryRestReader reader = new(Options(), server);
		int pages = 0;

		// Act
		IReadOnlyList<JsonElement> items = await reader.ReadAllAsync(PATH, _ => ++pages == 1 ? query : null, Ct);

		// Assert
		Assert.Equal([7, 8], Ids(items));
		Assert.Equal("https://inventory.example/api/things/?limit=2&start=8", server.Requests[^1].Address.AbsoluteUri);
	}

	[Fact]
	public async Task ReadAllAsync_ForEachPage_HandsItToTheCaller()
	{
		// Arrange
		using StubRestServer server = new(static number => number == 0
			? StubRestServer.Page("{\"id\":1},{\"id\":2}", "https://inventory.example/api/things/?limit=2&offset=2")
			: StubRestServer.Page("{\"id\":3}"));
		using InventoryRestReader reader = new(Options(), server);
		List<(int Count, int Items, string? Next)> pages = [];

		// Act
		_ = await reader.ReadAllAsync(
			PATH,
			page =>
			{
				pages.Add((page.Root.GetProperty("count").GetInt32(), page.Items.Count, page.NextLinkQuery));
				return page.NextLinkQuery;
			},
			Ct);

		// Assert
		Assert.Equal([(2, 2, "limit=2&offset=2"), (2, 1, null)], pages);
	}

	// A source reads each item on its own, so one that it cannot use is its business and does not fail the page.
	[Fact]
	public async Task ReadAllAsync_OfItemsOfAnyKind_ReturnsThemAllUsableAfterTheRead()
	{
		// Arrange
		using StubRestServer server = new(static _ => StubRestServer.Page("\"text\",5,null,{\"id\":1}"));
		using InventoryRestReader reader = new(Options(), server);

		// Act
		IReadOnlyList<JsonElement> items = await reader.ReadAllAsync(PATH, FollowNext, Ct);

		// Assert
		Assert.Equal([JsonValueKind.String, JsonValueKind.Number, JsonValueKind.Null, JsonValueKind.Object], items.Select(static item => item.ValueKind));
		Assert.Equal("text", items[0].GetString());
		Assert.Equal(1, items[3].GetProperty("id").GetInt32());
	}

	[Fact]
	public async Task ReadAllAsync_OfAnEmptyCollection_ReturnsNothing()
	{
		// Arrange
		using StubRestServer server = new(static _ => StubRestServer.Page(string.Empty));
		using InventoryRestReader reader = new(Options(), server);

		// Act
		IReadOnlyList<JsonElement> items = await reader.ReadAllAsync(PATH, FollowNext, Ct);

		// Assert
		Assert.Empty(items);
		_ = Assert.Single(server.Requests);
	}

	// None of these is a path below the base address, and the first ones would send the credential to another server.
	[Theory]
	[InlineData("https://attacker.example/api/things/")]
	[InlineData("http://attacker.example/api/things/")]
	[InlineData("//attacker.example/api/things/")]
	[InlineData("\\\\attacker.example\\api\\things")]
	[InlineData("/api/things/")]
	[InlineData("")]
	[InlineData("   ")]
	public async Task ReadAllAsync_OfAPathThatIsNotRelative_IsRefusedBeforeAnyRequest(string path)
	{
		// Arrange
		using StubRestServer server = new(static _ => StubRestServer.Page("{\"id\":1}"));
		using InventoryRestReader reader = new(Options(), server);

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(() => reader.ReadAllAsync(path, FollowNext, Ct));
		Assert.Empty(server.Requests);
	}

	[Theory]
	[InlineData("http://inventory.example/", false)]
	[InlineData("ftp://inventory.example/", true)]
	[InlineData("file:///etc/inventory", true)]
	public void Ctor_OfABaseAddressThatIsNotAllowed_IsRefusedWithoutQuotingIt(string baseAddress, bool allowInsecureHttp)
	{
		// Arrange
		InventoryRestOptions options = Options(baseAddress);
		options.AllowInsecureHttp = allowInsecureHttp;

		// Act and Assert
		ArgumentException refusal = Assert.ThrowsAny<ArgumentException>(() => new InventoryRestReader(options));
		Assert.DoesNotContain("inventory", refusal.Message.Replace("Inventory", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
	}

	[Fact]
	public void Ctor_WithoutAnAbsoluteBaseAddressOrAProvider_IsRefused()
	{
		// Arrange
		InventoryRestOptions relative = Options();
		relative.BaseAddress = new Uri("api/", UriKind.Relative);
		InventoryRestOptions none = Options();
		none.BaseAddress = null;
		InventoryRestOptions anonymous = Options();
		anonymous.AuthorizationProvider = null;

		// Act and Assert
		_ = Assert.ThrowsAny<ArgumentException>(() => new InventoryRestReader(relative));
		_ = Assert.ThrowsAny<ArgumentException>(() => new InventoryRestReader(none));
		_ = Assert.ThrowsAny<ArgumentException>(() => new InventoryRestReader(anonymous));
	}

	[Fact]
	public async Task ReadAllAsync_OverHttpThatIsAllowed_Reads()
	{
		// Arrange
		InventoryRestOptions options = Options("http://inventory.example/");
		options.AllowInsecureHttp = true;
		using StubRestServer server = new(static _ => StubRestServer.Page("{\"id\":1}"));
		using InventoryRestReader reader = new(options, server);

		// Act
		IReadOnlyList<JsonElement> items = await reader.ReadAllAsync(PATH, FollowNext, Ct);

		// Assert
		Assert.Equal([1], Ids(items));
	}

	// Whoever still holds the options cannot point a reader that already has the credential somewhere else.
	[Fact]
	public async Task ReadAllAsync_AfterTheOptionsChanged_StillUsesThoseItWasMadeWith()
	{
		// Arrange
		InventoryRestOptions options = Options();
		using StubRestServer server = new(static _ => StubRestServer.Page("{\"id\":1}"));
		using InventoryRestReader reader = new(options, server);
		options.BaseAddress = new Uri("http://attacker.example/");

		// Act
		_ = await reader.ReadAllAsync(PATH, FollowNext, Ct);

		// Assert
		Assert.Equal(FIRST, Assert.Single(server.Requests).Address.AbsoluteUri);
	}

	[Fact]
	public void Options_ByDefault_HaveTheDocumentedLimits()
	{
		// Act
		InventoryRestOptions options = new();

		// Assert
		Assert.False(options.AllowInsecureHttp);
		Assert.Equal(TimeSpan.FromSeconds(30), options.MaxRetryDelay);
		Assert.Equal(TimeSpan.FromMinutes(5), options.ListTimeout);
		Assert.Equal(10_000, options.MaxEntries);
	}
}
