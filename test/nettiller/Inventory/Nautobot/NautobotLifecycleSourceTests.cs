// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.NetTiller.Inventory.Lifecycle;
using GoldBull.NetTiller.Testing;

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// The hardware notices of the Device Lifecycle app, over a server in memory. The fixtures are invented and shaped as the serializer of the app writes them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NautobotLifecycleSourceTests : IDisposable
{
	private const string LIFECYCLE_PATH = "/api/plugins/nautobot-device-lifecycle-mgmt/hardware/";

	private const string ROUTER = "11000000-0000-4000-8000-000000000011";

	private readonly StubNautobotServer _server = new();

	private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero));

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => _server.Dispose();

	[Fact]
	public async Task ListDetailedAsync_DeviceTypeRecords_CarryTheModelAndTheDates()
	{
		LifecycleListing listing = await ListAsync();

		Assert.Equal(
			[
				new("Cisco", "ISR4331", "ISR4331/K9", new DateOnly(2025, 3, 31), new DateOnly(2026, 3, 31), new DateOnly(2027, 3, 31), new DateOnly(2030, 3, 31), "nautobot", "https://example.com/lifecycle/isr4331"),
				new DeviceLifecycleRecord("Arista", "DCS-7050SX3", "DCS-7050SX3-48YC8-F", null, null, null, new DateOnly(2028, 6, 30), "nautobot", null),
			],
			listing.Records);
	}

	/// <summary>A notice of an inventory item is not about a device type and is passed over; one that names no known device type is reported by its id.</summary>
	[Fact]
	public async Task ListDetailedAsync_RecordWithoutAModel_IsSkippedAndCounted()
	{
		ListLogger<NautobotLifecycleSource> logger = new();

		LifecycleListing listing = await ListAsync(logger: logger);

		Assert.Equal(
			[("35000000-0000-4000-8000-000000000004", SkippedLifecycleRowReason.MissingModel), ("34000000-0000-4000-8000-000000000005", SkippedLifecycleRowReason.MissingModel)],
			listing.SkippedRows.Select(static row => (row.Reference, row.Reason)));
		Assert.All(listing.SkippedRows, static row => Assert.Equal("nautobot", row.Source));
		(Microsoft.Extensions.Logging.EventId id, string text) = Assert.Single(logger.Entries);
		Assert.InRange(id.Id, 15200, 15299);
		Assert.Contains(" 2 ", text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("7", SkippedLifecycleRowReason.Unreadable, "item 1")]
	[InlineData("{ \"id\": \"00000000-0000-4000-8000-000000000007\", \"device_type\": [ 1 ] }", SkippedLifecycleRowReason.Unreadable, "00000000-0000-4000-8000-000000000007")]
	[InlineData("{ \"id\": \"00000000-0000-4000-8000-000000000007\", \"device_type\": { \"id\": \"" + ROUTER + "\" }, \"end_of_support\": \"31/03/2030\" }", SkippedLifecycleRowReason.InvalidField, "00000000-0000-4000-8000-000000000007")]
	[InlineData("{ \"id\": \"00000000-0000-4000-8000-000000000007\", \"device_type\": { \"id\": \"" + ROUTER + "\" }, \"documentation_url\": \"a\\nb\" }", SkippedLifecycleRowReason.InvalidField, "00000000-0000-4000-8000-000000000007")]
	[InlineData("{ \"id\": \"00000000-0000-4000-8000-000000000007\", \"device_type\": { \"id\": \"2f000000-0000-4000-8000-000000000020\" } }", SkippedLifecycleRowReason.MissingManufacturer, "00000000-0000-4000-8000-000000000007")]
	public async Task ListDetailedAsync_RecordThatCannotBeUsed_IsSkippedWithItsReason(string record, SkippedLifecycleRowReason reason, string reference)
	{
		_server.Lifecycle = _ => Page(1, record);
		_server.DeviceTypes = static () => Page(
			2,
			"{ \"id\": \"" + ROUTER + "\", \"manufacturer\": { \"name\": \"Cisco\" }, \"model\": \"ISR4331\" }",
			"{ \"id\": \"2f000000-0000-4000-8000-000000000020\", \"model\": \"unbranded\" }");

		LifecycleListing listing = await ListAsync();

		Assert.Empty(listing.Records);
		SkippedLifecycleRow row = Assert.Single(listing.SkippedRows);
		Assert.Equal((reason, reference), (row.Reason, row.Reference));
	}

	/// <summary>The app sorts its notices by dates that many of them share, so the pages are asked for in the order of the ids.</summary>
	[Fact]
	public async Task ListDetailedAsync_SeveralPages_AreReadInTheOrderOfTheIds()
	{
		_server.Lifecycle = static query => query.Contains("offset=1", StringComparison.Ordinal)
			? Page(2, Notice(2))
			: StubNautobotServer.Json("{\"count\":2,\"next\":\"https://nautobot.example.net" + LIFECYCLE_PATH + "?limit=1&offset=1\",\"results\":[" + Notice(1) + "]}");

		LifecycleListing listing = await ListAsync(static options => options.PageSize = 1);

		Assert.Equal(2, listing.Records.Count);
		string[] queries = [.. _server.Requests.Where(static request => request.AbsolutePath == LIFECYCLE_PATH).Select(static request => request.Query)];
		Assert.Equal(2, queries.Length);
		Assert.All(queries, static query => Assert.Contains("sort=id", query, StringComparison.Ordinal));
		Assert.All(queries, static query => Assert.Contains("limit=1", query, StringComparison.Ordinal));
	}

	[Fact]
	public async Task ListDetailedAsync_RecordThatComesTwice_IsOneRecord()
	{
		_server.Lifecycle = static _ => Page(1, Notice(1), Notice(1));

		LifecycleListing listing = await ListAsync();

		_ = Assert.Single(listing.Records);
		Assert.Empty(listing.SkippedRows);
	}

	[Fact]
	public async Task ListDetailedAsync_ListThatStaysShort_Fails()
	{
		_server.Lifecycle = static _ => Page(2, Notice(1), Notice(1));

		_ = await Assert.ThrowsAsync<InvalidDataException>(() => ListAsync());
	}

	[Fact]
	public async Task ListAsync_GivesTheRecordsOfTheDetailedListing()
	{
		using NautobotLifecycleSource source = Create();
		List<DeviceLifecycleRecord> records = [];

		await foreach (DeviceLifecycleRecord record in source.ListAsync(Ct))
		{
			records.Add(record);
		}

		Assert.Equal((await source.ListDetailedAsync(Ct)).Records, records);
		Assert.Equal("nautobot", source.Name);
		Assert.All(_server.Requests, static request => Assert.StartsWith("/api/", request.AbsolutePath, StringComparison.Ordinal));
		Assert.Contains(_server.Requests, static request => request.AbsolutePath == LIFECYCLE_PATH);
		Assert.Equal("Token " + NautobotTestData.TOKEN, _server.Authorizations[0]);
	}

	[Fact]
	public async Task ListDetailedAsync_ServerWithoutTheApp_SaysSo()
	{
		_server.Lifecycle = static _ => StubNautobotServer.Json("{\"detail\":\"Not found.\"}", HttpStatusCode.NotFound);

		HttpRequestException failure = await Assert.ThrowsAsync<HttpRequestException>(() => ListAsync());

		Assert.Equal(HttpStatusCode.NotFound, failure.StatusCode);
		Assert.Contains("nautobot-device-lifecycle-mgmt plugin is not installed", failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
		Assert.DoesNotContain(_server.Requests, static request => request.AbsolutePath == "/api/dcim/device-types/");
	}

	// Only a missing collection of the app means a missing app.
	[Theory]
	[InlineData(true, HttpStatusCode.InternalServerError)]
	[InlineData(false, HttpStatusCode.NotFound)]
	public async Task ListDetailedAsync_OtherFailure_FailsAsItIs(bool app, HttpStatusCode status)
	{
		if (app)
		{
			_server.Lifecycle = _ => StubNautobotServer.Json("{}", status);
		}
		else
		{
			_server.DeviceTypes = () => StubNautobotServer.Json("{}", status);
		}

		HttpRequestException failure = await Assert.ThrowsAsync<HttpRequestException>(() => ListAsync());

		Assert.Equal(status, failure.StatusCode);
		Assert.DoesNotContain("plugin", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(3, false)]
	[InlineData(2, true)]
	public async Task ListDetailedAsync_CollectionsThatTogetherPassTheListTimeout_Fail(int minutes, bool listed)
	{
		_server.Lifecycle = _ => Slow(minutes, "hardware-lifecycle.json");
		_server.DeviceTypes = () => Slow(minutes, "device-types.json");

		Task<LifecycleListing> listing = ListAsync(static options => options.Timeout = TimeSpan.FromHours(1));

		if (listed)
		{
			Assert.Equal(2, (await listing).Records.Count);
			return;
		}

		_ = await Assert.ThrowsAsync<TimeoutException>(() => listing);
	}

	[Theory]
	[InlineData(HttpStatusCode.OK)]
	[InlineData(HttpStatusCode.Forbidden)]
	public async Task ListDetailedAsync_ServerThatRepeatsTheToken_PutsItInNoLogOrFailure(HttpStatusCode status)
	{
		ListLogger<NautobotLifecycleSource> logger = new();
		_server.Lifecycle = _ => StubNautobotServer.Json($"{{\"detail\":\"{NautobotTestData.TOKEN}\"}}", status);

		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => ListAsync(logger: logger));

		Assert.DoesNotContain("secret-token", failure.ToString(), StringComparison.Ordinal);
		Assert.Empty(logger.Entries);
	}

	/// <summary>The dates reach a report over the model that the inventory source names.</summary>
	[Fact]
	public async Task BuildAsync_WithTheInventoryOfTheSameServer_ClassifiesTheDevices()
	{
		using NautobotInventorySource inventory = new(NautobotTestData.Options(), _server, _time);
		using NautobotLifecycleSource lifecycle = Create();

		LifecycleReport report = await new LifecycleReportBuilder(_time).BuildAsync(inventory, [lifecycle], new LifecycleReportOptions(), Ct);

		Assert.Equal(
			[("edge-router-1", LifecycleStatus.ExpiringSoon), ("access-switch-1", LifecycleStatus.Supported)],
			report.Devices.Select(static device => (device.Name, device.Lifecycle.Status)));
		Assert.Equal(2, report.SkippedRows.Count);
	}

	[Theory]
	[InlineData("two words", "Name")]
	[InlineData("nautobot", "BaseAddress")]
	public void Constructor_WithAWrongSetting_NamesIt(string name, string setting)
	{
		NautobotLifecycleOptions options = Options(o => o.Name = name);
		if (setting == "BaseAddress")
		{
			options.BaseAddress = null;
		}

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => new NautobotLifecycleSource(Microsoft.Extensions.Options.Options.Create(options)));

		Assert.Contains(setting, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-token", failure.Message, StringComparison.Ordinal);
	}

	internal static NautobotLifecycleOptions Options(Action<NautobotLifecycleOptions>? configure = null)
	{
		NautobotLifecycleOptions options = new() { BaseAddress = new Uri("https://nautobot.example.net/"), Token = NautobotTestData.TOKEN };
		configure?.Invoke(options);
		return options;
	}

	private static string Notice(int number) =>
		$$"""{ "id": "{{NautobotTestData.Id(number)}}", "device_type": { "id": "{{ROUTER}}" }, "end_of_support": "2030-03-31" }""";

	private static HttpResponseMessage Page(int count, params string[] items) =>
		StubNautobotServer.Json("{\"count\":" + count.ToString(CultureInfo.InvariantCulture) + ",\"next\":null,\"previous\":null,\"results\":[" + string.Join(',', items) + "]}");

	private NautobotLifecycleSource Create(Action<NautobotLifecycleOptions>? configure = null, ListLogger<NautobotLifecycleSource>? logger = null) =>
		new(Options(configure), _server, _time, logger);

	private async Task<LifecycleListing> ListAsync(Action<NautobotLifecycleOptions>? configure = null, ListLogger<NautobotLifecycleSource>? logger = null)
	{
		using NautobotLifecycleSource source = Create(configure, logger);
		return await source.ListDetailedAsync(Ct);
	}

	private HttpResponseMessage Slow(int minutes, string fixture)
	{
		_time.Advance(TimeSpan.FromMinutes(minutes));
		return StubNautobotServer.Fixture(fixture);
	}
}
