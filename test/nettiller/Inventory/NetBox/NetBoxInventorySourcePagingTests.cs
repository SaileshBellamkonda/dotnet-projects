// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// How the device collection is read: by the id cursor, by offset from a server that does not take the cursor, and not at all when a page is missing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetBoxInventorySourcePagingTests : IDisposable
{
	private const string FIELDS = "fields=id,name,status,device_type,role,platform,site,primary_ip4,primary_ip6,serial,tags,custom_fields";

	private readonly StubNetBoxServer _server = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => _server.Dispose();

	[Fact]
	public async Task ReadDevices_CursorServer_AsksForTheIdAfterTheLastOne()
	{
		// Act
		IReadOnlyList<JsonElement> items = await ReadAsync();

		// Assert
		Assert.Equal([1, 2, 3, 4, 5, 6], Ids(items));
		Assert.Equal([$"?{FIELDS}&limit=500&start=0", $"?{FIELDS}&limit=500&start=4"], Queries());
		Assert.All(_server.Requests, static request => Assert.Equal("/api/dcim/devices/", request.AbsolutePath));
	}

	// The status filter is left to the mapping, so that a device it leaves out can be reported.
	[Fact]
	public async Task ReadDevices_Filters_AreSentWithEveryPageExceptTheStatus()
	{
		// Act
		_ = await ReadAsync(static options =>
		{
			options.PageSize = 3;
			options.Filters.Sites.Add("oslo-north");
			options.Filters.Sites.Add("oslo south&x=1");
			options.Filters.Roles.Add("edge-router");
			options.Filters.Tags.Add("core");
			options.Filters.Platforms.Add("cisco-ios-xe");
			options.Filters.Statuses.Add("staged");
		});

		// Assert
		string filtered = $"?{FIELDS}&site=oslo-north&site=oslo%20south%26x%3D1&role=edge-router&tag=core&platform=cisco-ios-xe&limit=3";
		Assert.Equal([filtered + "&start=0", filtered + "&start=4"], Queries());
	}

	[Theory]
	[InlineData("nbt_key.secret", "Bearer nbt_key.secret")]
	[InlineData("0123456789abcdef", "Token 0123456789abcdef")]
	public async Task ReadDevices_Token_IsSentWithTheSchemeOfItsKind(string token, string expected)
	{
		// Act
		_ = await ReadAsync(options => options.Token = token);

		// Assert
		Assert.Equal([expected, expected], _server.Authorizations);
	}

	[Fact]
	public async Task ReadDevices_TokenProvider_IsAskedForEveryRequest()
	{
		// Arrange
		int calls = 0;

		// Act
		_ = await ReadAsync(options =>
		{
			options.Token = null;
			options.TokenProvider = _ => ValueTask.FromResult("nbt_" + ++calls);
		});

		// Assert
		Assert.Equal(["Bearer nbt_1", "Bearer nbt_2"], _server.Authorizations);
	}

	[Fact]
	public async Task ReadDevices_EmptyTokenOfTheProvider_SendsNothing()
	{
		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync(static options =>
		{
			options.Token = null;
			options.TokenProvider = static _ => ValueTask.FromResult(string.Empty);
		}));

		// Assert
		Assert.Empty(_server.Requests);
	}

	// A server before 4.6 passes over start, and shows it by a count in its answer.
	[Theory]
	[InlineData(0)]
	[InlineData(3)]
	public async Task ReadDevices_ServerThatCounts_IsReadByOffsetFromTheBeginning(int devices)
	{
		// Arrange
		long[] ids = [.. Enumerable.Range(1, devices).Select(static id => (long)id)];
		_server.Devices = query => Page(ids.Skip((int)(Value(query, "offset") ?? 0)).Take(2), ids.Length, (Value(query, "offset") ?? 0) + 2 < ids.Length);

		// Act
		IReadOnlyList<JsonElement> items = await ReadAsync(static options => options.PageSize = 2);

		// Assert
		Assert.Equal(ids, Ids(items));
		Assert.Equal(
			devices == 0
				? [$"?{FIELDS}&limit=2&start=0", $"?{FIELDS}&limit=2&offset=0"]
				: [$"?{FIELDS}&limit=2&start=0", $"?{FIELDS}&limit=2&offset=0", $"?{FIELDS}&limit=2&offset=2"],
			Queries());
	}

	// The next offset follows what was read, so a server that caps the page below the page size loses nothing.
	[Fact]
	public async Task ReadDevices_ServerThatCapsAnOffsetPage_IsReadWhole()
	{
		// Arrange
		long[] ids = [1, 2, 3, 4, 5];
		_server.Devices = query => Page(ids.Skip((int)(Value(query, "offset") ?? 0)).Take(2), ids.Length, (Value(query, "offset") ?? 0) + 2 < ids.Length);

		// Act
		IReadOnlyList<JsonElement> items = await ReadAsync();

		// Assert
		Assert.Equal(ids, Ids(items));
	}

	// A server that ignores start without a count repeats ids below the cursor, which starts the listing over by offset.
	[Fact]
	public async Task ReadDevices_ServerThatIgnoresStartAndDoesNotCount_IsStillReadWhole()
	{
		// Arrange
		long[] ids = [1, 2, 3, 4];
		_server.Devices = query => Page(ids.Skip((int)(Value(query, "offset") ?? 0)).Take(2), count: null, (Value(query, "offset") ?? 0) + 2 < ids.Length);

		// Act
		IReadOnlyList<JsonElement> items = await ReadAsync(static options => options.PageSize = 2);

		// Assert
		Assert.Equal(ids, Ids(items));
		Assert.Equal(
			[$"?{FIELDS}&limit=2&start=0", $"?{FIELDS}&limit=2&start=3", $"?{FIELDS}&limit=2&offset=0", $"?{FIELDS}&limit=2&offset=2"],
			Queries());
	}

	[Theory]
	[InlineData(null)]
	[InlineData(9)]
	public async Task ReadDevices_ServerThatIgnoresStartAndOffset_Fails(int? count)
	{
		// Arrange
		_server.Devices = _ => Page([1, 2], count, next: true);

		// Act and Assert
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(static options => options.MaxEntries = 5));
	}

	[Theory]
	[InlineData("start=4")]
	[InlineData("offset=3")]
	public async Task ReadDevices_LaterPageThatFails_GivesNothing(string failing)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(failing);
		bool counts = failing.StartsWith("offset", StringComparison.Ordinal);
		_server.Devices = query => query.Contains(failing, StringComparison.Ordinal)
			? StubNetBoxServer.Json("{}", HttpStatusCode.InternalServerError)
			: Page([1, 2, 3], counts ? 6 : null, next: true);

		// Act
		HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(() => ReadAsync());

		// Assert
		Assert.Equal(HttpStatusCode.InternalServerError, exception.StatusCode);
	}

	// Without a readable id there is no cursor to go on with, and stopping would give a short list.
	[Fact]
	public async Task ReadDevices_PageWithoutAReadableIdThatNamesAnother_Fails()
	{
		// Arrange
		_server.Devices = static _ => StubNetBoxServer.Json("{\"count\":null,\"next\":\"https://netbox.example.net/api/dcim/devices/?start=9\",\"results\":[{\"id\":\"eight\"},7]}");

		// Act and Assert
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync());
	}

	[Fact]
	public async Task ReadDevices_ItemThatCannotBeRead_IsKeptForTheMappingAndPassesTheCursor()
	{
		// Arrange
		_server.Devices = static query => query.Contains("start=0", StringComparison.Ordinal)
			? StubNetBoxServer.Json("{\"count\":null,\"next\":\"?start=6\",\"results\":[{\"id\":5},{\"id\":\"six\"},null]}")
			: Page([8], count: null, next: false);

		// Act
		IReadOnlyList<JsonElement> items = await ReadAsync();

		// Assert
		Assert.Equal(4, items.Count);
		Assert.EndsWith("&start=6", _server.Requests[^1].Query, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ReadDevices_Items_CanBeReadAsDevices()
	{
		// Act
		NetBoxDevice device = AsDevice((await ReadAsync())[0]);

		// Assert
		Assert.Equal((1L, "edge-router-1", "active"), (device.Id, device.Name, device.Status?.Value));
		Assert.Equal((11L, "Cisco", "ISR4331"), (device.DeviceType?.Id, device.DeviceType?.Manufacturer?.Name, device.DeviceType?.Model));
		Assert.Equal(("Edge router", "Cisco IOS XE", "Oslo North"), (device.Role?.Name, device.Platform?.Name, device.Site?.Name));
		Assert.Equal(("192.0.2.1/24", "2001:db8::1/64"), (device.PrimaryIPv4?.Address, device.PrimaryIPv6?.Address));
		Assert.Equal("SN-0001", device.Serial);
		Assert.Equal(["core", "wan"], device.Tags?.Select(static tag => tag?.Name));
		Assert.Equal(2222, device.CustomFields?["ssh_port"].GetInt32());
	}

	[Fact]
	public async Task ReadDevices_MembersOfANewerRelease_ArePassedOver()
	{
		// Arrange
		_server.Devices = static _ => StubNetBoxServer.Json(
			"{\"count\":null,\"next\":null,\"estimated\":true,\"results\":[{\"id\":3,\"name\":\"edge-3\",\"airflow\":{\"value\":\"front\"},\"site\":{\"name\":\"Oslo\",\"region\":{}}}]}");

		// Act
		NetBoxDevice device = AsDevice(Assert.Single(await ReadAsync()));

		// Assert
		Assert.Equal((3L, "edge-3", "Oslo"), (device.Id, device.Name, device.Site?.Name));
	}

	// By offset a device removed between two pages moves the later ones, so that one is never asked for. The count shows it.
	[Fact]
	public async Task ReadDevices_CollectionThatShrinksBetweenOffsetPages_IsReadAgain()
	{
		// Arrange: the first device goes away after the first offset page.
		long[] ids = [1, 2, 3, 4, 5];
		bool removed = false;
		_server.Devices = query =>
		{
			long offset = Value(query, "offset") ?? 0;
			HttpResponseMessage page = Page(ids.Skip((int)offset).Take(2), ids.Length, offset + 2 < ids.Length);
			if (!removed && Value(query, "offset") == 0)
			{
				(removed, ids) = (true, [2, 3, 4, 5]);
			}

			return page;
		};

		// Act
		IReadOnlyList<JsonElement> items = await ReadAsync(static options => options.PageSize = 2);

		// Assert
		Assert.Equal([2, 3, 4, 5], Ids(items));
	}

	[Fact]
	public async Task ReadDevices_CollectionThatKeepsChanging_Fails()
	{
		// Arrange
		int count = 100;
		_server.Devices = query => Page([(Value(query, "offset") ?? 0) + 1], count++, next: (Value(query, "offset") ?? 0) < 3);

		// Act and Assert
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync());
	}

	// The count stays, and what is read is short of it: a device is missing, or one came twice in place of another.
	[Theory]
	[InlineData(new long[] { 1, 2 }, new long[] { 3 })]
	[InlineData(new long[] { 1, 2 }, new long[] { 2, 3 })]
	public async Task ReadDevices_FewerDevicesThanTheServerCounts_Fails(long[] first, long[] second)
	{
		// Arrange
		_server.Devices = query => (Value(query, "offset") ?? 0) == 0 ? Page(first, 4, next: true) : Page(second, 4, next: false);

		// Act
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync());

		// Assert: one cursor request and two attempts of two pages each.
		Assert.Equal(5, _server.Requests.Count);
	}

	[Fact]
	public async Task ReadDevices_ItemWithoutAnIdByOffset_CountsAsOneDevice()
	{
		// Arrange
		_server.Devices = static _ => StubNetBoxServer.Json("{\"count\":2,\"next\":null,\"results\":[{\"id\":1},{\"id\":\"two\"}]}");

		// Act
		IReadOnlyList<JsonElement> items = await ReadAsync();

		// Assert
		Assert.Equal(2, items.Count);
	}

	// The cursor follows ids that go up. A page in another order would move it past devices that were not read.
	[Theory]
	[InlineData(new long[] { 4, 2 })]
	[InlineData(new long[] { 2, 2 })]
	public async Task ReadDevices_CursorPageWhoseIdsDoNotGoUp_IsReadByOffset(long[] page)
	{
		// Arrange
		_server.Devices = query => Value(query, "offset") is null
			? Page(page, count: null, next: Value(query, "start") == 0)
			: Page([1, 2, 3, 4], count: null, next: false);

		// Act
		IReadOnlyList<JsonElement> items = await ReadAsync();

		// Assert
		Assert.Equal([1, 2, 3, 4], Ids(items));
		Assert.Equal([$"?{FIELDS}&limit=500&start=0", $"?{FIELDS}&limit=500&offset=0"], Queries());
	}

	private static NetBoxDevice AsDevice(JsonElement item) => item.Deserialize(NetBoxJsonContext.Default.NetBoxDevice)!;

	private static long[] Ids(IReadOnlyList<JsonElement> items) => [.. items.Select(static item => item.GetProperty("id").GetInt64())];

	// One page holding devices of these ids, with the next link that a server of either kind gives; only its presence counts.
	private static HttpResponseMessage Page(IEnumerable<long> ids, int? count, bool next) =>
		StubNetBoxServer.Json(
			"{\"count\":" + (count?.ToString(CultureInfo.InvariantCulture) ?? "null")
			+ ",\"next\":" + (next ? "\"https://netbox.example.net/api/dcim/devices/?limit=2&start=99\"" : "null")
			+ ",\"results\":[" + string.Join(',', ids.Select(static id => NetBoxTestData.Device((int)id, "device-" + id.ToString(CultureInfo.InvariantCulture)))) + "]}");

	private static long? Value(string query, string name) =>
		query.TrimStart('?').Split('&').FirstOrDefault(part => part.StartsWith(name + "=", StringComparison.Ordinal)) is { } part
			? long.Parse(part.AsSpan(name.Length + 1), CultureInfo.InvariantCulture)
			: null;

	private string[] Queries() => [.. _server.Requests.Select(static request => request.Query)];

	private async Task<IReadOnlyList<JsonElement>> ReadAsync(Action<NetBoxInventoryOptions>? configure = null)
	{
		using NetBoxInventorySource source = new(NetBoxTestData.Options(configure), _server);
		return await source.ReadDevicesAsync(Ct);
	}
}
