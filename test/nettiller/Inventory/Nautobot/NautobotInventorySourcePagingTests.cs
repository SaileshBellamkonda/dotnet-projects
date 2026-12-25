// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json;

using GoldBull.NetTiller.Testing;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// How the collections of a listing are read, by <c>limit</c> and <c>offset</c> and whole or not at all, and what is read of an item.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NautobotInventorySourcePagingTests : IDisposable
{
	private readonly StubNautobotServer _server = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => _server.Dispose();

	[Fact]
	public async Task ReadDevices_TwoPages_AsksByLimitAndOffsetAtDepthOne()
	{
		IReadOnlyList<JsonElement> items = await ReadAsync();

		Assert.Equal(Enumerable.Range(1, 6).Select(NautobotTestData.Id), Ids(items));
		Assert.Equal([0, 3], _server.Requests.Select(static request => Value(request.Query, "offset")));
		Assert.All(_server.Requests, static request =>
		{
			Assert.Equal("/api/dcim/devices/", request.AbsolutePath);
			Assert.Equal(1, Value(request.Query, "depth"));
			Assert.Equal(500, Value(request.Query, "limit"));
			// Devices can share a name or have none, so only the order of the ids keeps each on its page.
			Assert.Contains("sort=id", request.Query, StringComparison.Ordinal);
		});
	}

	// The status filter is applied by the mapping, so that the devices it leaves out are known.
	[Fact]
	public async Task ReadDevices_Filters_AreSentToTheServerButNotTheStatus()
	{
		_ = await ReadAsync(static options =>
		{
			options.Filters.Locations.Add("Oslo North");
			options.Filters.Roles.Add("Edge router");
			options.Filters.Tags.Add("core");
			options.Filters.Platforms.Add("Cisco IOS XE");
			options.Filters.Statuses.Add("Planned");
		});

		Assert.All(_server.Requests, static request =>
		{
			Assert.Contains("&location=Oslo%20North", request.Query, StringComparison.Ordinal);
			Assert.Contains("&role=Edge%20router", request.Query, StringComparison.Ordinal);
			Assert.Contains("&tags=core", request.Query, StringComparison.Ordinal);
			Assert.Contains("&platform=Cisco%20IOS%20XE", request.Query, StringComparison.Ordinal);
			Assert.DoesNotContain("status=", request.Query, StringComparison.Ordinal);
		});
	}

	// The recorded next link names another host: the token stays with the configured server.
	[Fact]
	public async Task ReadDevices_EveryRequest_SendsTheTokenToTheConfiguredServerOnly()
	{
		_ = await ReadAsync();

		Assert.Equal(["Token " + NautobotTestData.TOKEN, "Token " + NautobotTestData.TOKEN], _server.Authorizations);
		Assert.All(_server.Requests, static request => Assert.Equal("https://nautobot.example.net", request.GetLeftPart(UriPartial.Authority)));
	}

	[Fact]
	public async Task ReadDevices_FailingLaterPage_GivesNothing()
	{
		_server.Devices = static query => Value(query, "offset") == 0
			? Page([1, 2], 4, next: true)
			: StubNautobotServer.Json("{}", HttpStatusCode.InternalServerError);

		_ = await Assert.ThrowsAsync<HttpRequestException>(() => ReadAsync());
	}

	// A device removed between two pages moves the later ones, so that one is never asked for. The count shows it.
	[Fact]
	public async Task ReadDevices_CollectionThatShrinksBetweenPages_IsReadAgain()
	{
		int[] numbers = [1, 2, 3, 4, 5];
		bool removed = false;
		_server.Devices = query =>
		{
			int offset = (int)Value(query, "offset")!.Value;
			HttpResponseMessage page = Page(numbers.Skip(offset).Take(2), numbers.Length, offset + 2 < numbers.Length);
			if (!removed && offset == 0)
			{
				(removed, numbers) = (true, [2, 3, 4, 5]);
			}

			return page;
		};

		IReadOnlyList<JsonElement> items = await ReadAsync(static options => options.PageSize = 2);

		int[] expected = [2, 3, 4, 5];
		Assert.Equal(expected.Select(NautobotTestData.Id), Ids(items));
	}

	[Fact]
	public async Task ReadDevices_CollectionThatKeepsChanging_Fails()
	{
		int count = 100;
		_server.Devices = query =>
		{
			int offset = (int)Value(query, "offset")!.Value;
			return Page([offset + 1], count++, next: offset < 3);
		};

		_ = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync());
	}

	// The count stays, and what is read is short of it: a device is missing, or one came twice in place of another.
	[Theory]
	[InlineData(new[] { 1, 2 }, new[] { 3 })]
	[InlineData(new[] { 1, 2 }, new[] { 2, 3 })]
	public async Task ReadDevices_FewerDevicesThanTheServerCounts_Fails(int[] first, int[] second)
	{
		_server.Devices = query => Value(query, "offset") == 0 ? Page(first, 4, next: true) : Page(second, 4, next: false);

		_ = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync());

		// Two attempts of two pages each.
		Assert.Equal(4, _server.Requests.Count);
	}

	[Fact]
	public async Task ReadDevices_ItemWithoutAnId_CountsAsOneDevice()
	{
		_server.Devices = static _ => StubNautobotServer.Json("{\"count\":2,\"next\":null,\"results\":[{\"id\":\"" + NautobotTestData.Id(1) + "\"},{\"id\":7}]}");

		IReadOnlyList<JsonElement> items = await ReadAsync();

		Assert.Equal(2, items.Count);
		Assert.Single(_server.Requests);
	}

	// The ids are no numbers and the server orders devices by name, so no order of them may be expected.
	[Fact]
	public async Task ReadDevices_IdsInNoOrder_AreReadOnce()
	{
		_server.Devices = static query => Value(query, "offset") == 0 ? Page([9, 2], 4, next: true) : Page([7, 1], 4, next: false);

		IReadOnlyList<JsonElement> items = await ReadAsync();

		int[] expected = [9, 2, 7, 1];
		Assert.Equal(expected.Select(NautobotTestData.Id), Ids(items));
		Assert.Equal(2, _server.Requests.Count);
	}

	/// <summary>A device of depth 1 names no manufacturer, so the device types are read too, once, and joined by id.</summary>
	[Fact]
	public async Task ReadCollections_ReadsTheDevicesAndThenTheDeviceTypesAtDepthOne()
	{
		using NautobotInventorySource source = new(NautobotTestData.Options(static options => options.Filters.Tags.Add("core")), _server);

		(IReadOnlyList<JsonElement> devices, IReadOnlyList<JsonElement> deviceTypes) = await source.ReadCollectionsAsync(Ct);

		Assert.Equal(6, devices.Count);
		Assert.Equal(3, deviceTypes.Count);
		Uri request = Assert.Single(_server.Requests, static request => request.AbsolutePath == "/api/dcim/device-types/");
		Assert.Equal("?depth=1&sort=id&limit=500&offset=0", request.Query);
		Assert.Equal("Token " + NautobotTestData.TOKEN, _server.Authorizations[^1]);
	}

	// Each collection stays within the limit on its own; the two together do not.
	[Theory]
	[InlineData(3, false)]
	[InlineData(2, true)]
	public async Task ReadCollections_ThatTogetherPassTheListTimeout_Fail(int minutes, bool read)
	{
		ManualTimeProvider time = new();
		_server.Devices = _ =>
		{
			time.Advance(TimeSpan.FromMinutes(minutes));
			return Page([1], 1, next: false);
		};
		_server.DeviceTypes = () =>
		{
			time.Advance(TimeSpan.FromMinutes(minutes));
			return StubNautobotServer.Fixture("device-types.json");
		};

		// The limit of one request is not what this test is about.
		using NautobotInventorySource source = new(NautobotTestData.Options(static options => options.Timeout = TimeSpan.FromHours(1)), _server, time);
		Task<(IReadOnlyList<JsonElement> Devices, IReadOnlyList<JsonElement> DeviceTypes)> listing = source.ReadCollectionsAsync(Ct);

		if (read)
		{
			Assert.Single((await listing).Devices);
			return;
		}

		TimeoutException failure = await Assert.ThrowsAsync<TimeoutException>(() => listing);
		Assert.Null(failure.InnerException);
	}

	[Theory]
	[InlineData(HttpStatusCode.OK)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.InternalServerError)]
	public async Task ReadDevices_ServerThatRepeatsTheToken_PutsItInNoFailure(HttpStatusCode status)
	{
		// The server says the token back in a body that is no page, and in the reason of the failure.
		_server.Devices = _ => StubNautobotServer.Json($"{{\"detail\":\"{NautobotTestData.TOKEN}\"}}", status);

		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => ReadAsync());

		Assert.DoesNotContain("secret-token", failure.ToString(), StringComparison.Ordinal);
	}

	// The recorded pages hold many members that are not read; a newer server may add more.
	[Fact]
	public async Task ReadDevices_RecordedDevices_AreReadWithTheMembersTheyNeed()
	{
		IReadOnlyList<JsonElement> items = await ReadAsync();

		NautobotDevice device = items[0].Deserialize(NautobotJsonContext.Default.NautobotDevice)!;

		Assert.Equal(
			(NautobotTestData.Id(1), "edge-router-1", "Active", "Edge router", "Oslo North", "192.0.2.1/24", "2001:db8::1/64", "SN-0001"),
			(device.Id, device.Name, device.Status?.Name, device.Role?.Name, device.Location?.Name, device.PrimaryIPv4?.Address, device.PrimaryIPv6?.Address, device.Serial));
		Assert.Equal(("Cisco IOS XE", "cisco_xe"), (device.Platform?.Name, device.Platform?.NetworkDriver));
		Assert.Equal("cisco_xe", device.Platform?.NetworkDriverMappings?["netmiko"].GetString());
		Assert.Equal("ISR4331", device.DeviceType?.Model);
		Assert.Equal(["core", "wan"], device.Tags?.Select(static tag => tag?.Name));
		Assert.Equal(2222, device.CustomFields?["ssh_port"].GetInt32());
	}

	[Fact]
	public async Task DeviceTypes_ById_GiveWhatTheDeviceListingLeavesOut()
	{
		using NautobotInventorySource source = new(NautobotTestData.Options(), _server);
		(IReadOnlyList<JsonElement> devices, IReadOnlyList<JsonElement> deviceTypes) = await source.ReadCollectionsAsync(Ct);
		string id = devices[0].GetProperty("device_type").GetProperty("id").GetString()!;
		using JsonDocument broken = JsonDocument.Parse("[5,{\"id\":7},{\"model\":\"no id\"}]");

		Dictionary<string, NautobotDeviceType> types = NautobotDeviceTypes.ById([.. deviceTypes, .. broken.RootElement.EnumerateArray()]);

		Assert.Equal(3, types.Count);
		Assert.Equal(("Cisco", "ISR4331/K9"), (types[id].Manufacturer?.Name, types[id].PartNumber));
	}

	private static HttpResponseMessage Page(IEnumerable<int> numbers, int count, bool next) =>
		StubNautobotServer.Json(
			"{\"count\":" + count.ToString(CultureInfo.InvariantCulture)
			+ ",\"next\":" + (next ? "\"https://nautobot.example.net/api/dcim/devices/?offset=1\"" : "null")
			+ ",\"results\":[" + string.Join(',', numbers.Select(static number => "{\"id\":\"" + NautobotTestData.Id(number) + "\"}")) + "]}");

	private static long? Value(string query, string name) =>
		query.TrimStart('?').Split('&')
			.Where(part => part.StartsWith(name + "=", StringComparison.Ordinal))
			.Select(part => (long?)long.Parse(part[(name.Length + 1)..], CultureInfo.InvariantCulture))
			.SingleOrDefault();

	private static IEnumerable<string> Ids(IReadOnlyList<JsonElement> items) => items.Select(static item => item.GetProperty("id").GetString()!);

	private async Task<IReadOnlyList<JsonElement>> ReadAsync(Action<NautobotInventoryOptions>? configure = null)
	{
		using NautobotInventorySource source = new(NautobotTestData.Options(configure), _server);

		return await source.ReadDevicesAsync(Ct);
	}
}
