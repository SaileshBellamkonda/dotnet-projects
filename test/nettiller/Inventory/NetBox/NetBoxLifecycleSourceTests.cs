// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.NetTiller.Inventory.Lifecycle;
using GoldBull.NetTiller.Testing;

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The records of the netbox-lifecycle plugin, over a server in memory. The fixtures are invented and shaped as the serializer of the plugin writes them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetBoxLifecycleSourceTests : IDisposable
{
	private readonly StubNetBoxServer _server = new();

	private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero));

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => _server.Dispose();

	[Fact]
	public async Task ListDetailedAsync_DeviceTypeRecords_CarryTheModelAndTheDates()
	{
		LifecycleListing listing = await ListAsync();

		Assert.Equal(
			[
				new("Cisco", "ISR4331", "ISR4331/K9", new DateOnly(2025, 3, 31), new DateOnly(2026, 3, 31), new DateOnly(2027, 3, 31), new DateOnly(2030, 3, 31), "netbox", "https://example.com/lifecycle/isr4331"),
				new DeviceLifecycleRecord("Arista", "DCS-7050SX3", "DCS-7050SX3-48YC8-F", null, null, null, new DateOnly(2028, 6, 30), "netbox", null),
			],
			listing.Records);
	}

	/// <summary>A record of a module type is not about a device and is passed over; a device record that names no known model is reported by its id.</summary>
	[Fact]
	public async Task ListDetailedAsync_RecordWithoutAModel_IsSkippedAndCounted()
	{
		ListLogger<NetBoxLifecycleSource> logger = new();

		LifecycleListing listing = await ListAsync(logger: logger);

		Assert.Equal(
			[("4", SkippedLifecycleRowReason.MissingModel), ("5", SkippedLifecycleRowReason.MissingModel)],
			listing.SkippedRows.Select(static row => (row.Reference, row.Reason)));
		Assert.All(listing.SkippedRows, static row => Assert.Equal("netbox", row.Source));
		(Microsoft.Extensions.Logging.EventId id, string text) = Assert.Single(logger.Entries);
		Assert.InRange(id.Id, 15100, 15199);
		Assert.Contains(" 2 ", text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("7", SkippedLifecycleRowReason.Unreadable, "item 1")]
	[InlineData("{ \"id\": 7, \"assigned_object_type\": [ 1 ] }", SkippedLifecycleRowReason.Unreadable, "7")]
	[InlineData("{ \"id\": 7, \"assigned_object_type\": \"dcim.devicetype\", \"assigned_object_id\": 11, \"end_of_support\": \"31/03/2030\" }", SkippedLifecycleRowReason.InvalidField, "7")]
	[InlineData("{ \"id\": 7, \"assigned_object_type\": \"dcim.devicetype\", \"assigned_object_id\": 11, \"documentation\": \"a\\nb\" }", SkippedLifecycleRowReason.InvalidField, "7")]
	[InlineData("{ \"id\": 7, \"assigned_object_type\": \"dcim.devicetype\", \"assigned_object_id\": 20 }", SkippedLifecycleRowReason.MissingManufacturer, "7")]
	[InlineData("{ \"id\": 7, \"assigned_object_type\": \"dcim.devicetype\", \"assigned_object_id\": 21 }", SkippedLifecycleRowReason.InvalidField, "7")]
	public async Task ListDetailedAsync_RecordThatCannotBeUsed_IsSkippedWithItsReason(string record, SkippedLifecycleRowReason reason, string reference)
	{
		_server.Lifecycle = () => Page(record);
		_server.DeviceTypes = static () => Page(
			"{ \"id\": 11, \"manufacturer\": { \"name\": \"Cisco\" }, \"model\": \"ISR4331\" }",
			"{ \"id\": 20, \"model\": \"unbranded\" }",
			"{ \"id\": 21, \"manufacturer\": { \"name\": \"Cisco\" }, \"model\": \"bad\\u0007model\" }");

		LifecycleListing listing = await ListAsync();

		Assert.Empty(listing.Records);
		SkippedLifecycleRow row = Assert.Single(listing.SkippedRows);
		Assert.Equal((reason, reference), (row.Reason, row.Reference));
	}

	[Fact]
	public async Task ListDetailedAsync_RecordThatComesTwice_IsOneRecord()
	{
		const string RECORD = "{ \"id\": 7, \"assigned_object_type\": \"dcim.devicetype\", \"assigned_object_id\": 11 }";
		_server.Lifecycle = static () => Page(RECORD, RECORD);

		LifecycleListing listing = await ListAsync();

		_ = Assert.Single(listing.Records);
		Assert.Empty(listing.SkippedRows);
	}

	[Fact]
	public async Task ListAsync_GivesTheRecordsOfTheDetailedListing()
	{
		using NetBoxLifecycleSource source = Create();
		List<DeviceLifecycleRecord> records = [];

		await foreach (DeviceLifecycleRecord record in source.ListAsync(Ct))
		{
			records.Add(record);
		}

		Assert.Equal((await source.ListDetailedAsync(Ct)).Records, records);
		Assert.Equal("netbox", source.Name);
		Assert.All(_server.Requests, static request => Assert.StartsWith("/api/", request.AbsolutePath, StringComparison.Ordinal));
		Assert.Contains(_server.Requests, static request => request.AbsolutePath == "/api/plugins/lifecycle/hardwarelifecycle/");
		Assert.Equal("Bearer " + NetBoxTestData.TOKEN, _server.Authorizations[0]);
	}

	[Fact]
	public async Task ListDetailedAsync_ServerWithoutThePlugin_SaysSo()
	{
		_server.Lifecycle = static () => StubNetBoxServer.Json("{\"detail\":\"Not found.\"}", HttpStatusCode.NotFound);

		HttpRequestException failure = await Assert.ThrowsAsync<HttpRequestException>(() => ListAsync());

		Assert.Equal(HttpStatusCode.NotFound, failure.StatusCode);
		Assert.Contains("netbox-lifecycle", failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
		Assert.DoesNotContain(_server.Requests, static request => request.AbsolutePath == "/api/dcim/device-types/");
	}

	// Only a missing plugin collection means a missing plugin.
	[Theory]
	[InlineData(true, HttpStatusCode.InternalServerError)]
	[InlineData(false, HttpStatusCode.NotFound)]
	public async Task ListDetailedAsync_OtherFailure_FailsAsItIs(bool plugin, HttpStatusCode status)
	{
		if (plugin)
		{
			_server.Lifecycle = () => StubNetBoxServer.Json("{}", status);
		}
		else
		{
			_server.DeviceTypes = () => StubNetBoxServer.Json("{}", status);
		}

		HttpRequestException failure = await Assert.ThrowsAsync<HttpRequestException>(() => ListAsync());

		Assert.Equal(status, failure.StatusCode);
		Assert.DoesNotContain("netbox-lifecycle", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(3, false)]
	[InlineData(2, true)]
	public async Task ListDetailedAsync_CollectionsThatTogetherPassTheListTimeout_Fail(int minutes, bool listed)
	{
		_server.Lifecycle = () => Slow(minutes, "hardware-lifecycle.json");
		_server.DeviceTypes = () => Slow(minutes, "device-types.json");

		Task<LifecycleListing> listing = ListAsync(options: static options => options.Timeout = TimeSpan.FromHours(1));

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
		ListLogger<NetBoxLifecycleSource> logger = new();
		_server.Lifecycle = () => StubNetBoxServer.Json($"{{\"detail\":\"{NetBoxTestData.TOKEN}\"}}", status);

		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => ListAsync(logger: logger));

		Assert.DoesNotContain("secret-token", failure.ToString(), StringComparison.Ordinal);
		Assert.Empty(logger.Entries);
	}

	/// <summary>The dates reach a report over the model that the inventory source names.</summary>
	[Fact]
	public async Task BuildAsync_WithTheInventoryOfTheSameServer_ClassifiesTheDevices()
	{
		using NetBoxInventorySource inventory = new(NetBoxTestData.Options(), _server, _time);
		using NetBoxLifecycleSource lifecycle = Create();

		LifecycleReport report = await new LifecycleReportBuilder(_time).BuildAsync(inventory, [lifecycle], new LifecycleReportOptions(), Ct);

		Assert.Equal(
			[("edge-router-1", LifecycleStatus.ExpiringSoon), ("access-switch-1", LifecycleStatus.Supported)],
			report.Devices.Select(static device => (device.Name, device.Lifecycle.Status)));
		Assert.Equal(2, report.SkippedRows.Count);
	}

	[Theory]
	[InlineData("two words", "Name")]
	[InlineData("netbox", "BaseAddress")]
	public void Constructor_WithAWrongSetting_NamesIt(string name, string setting)
	{
		NetBoxLifecycleOptions options = Options(o => o.Name = name);
		if (setting == "BaseAddress")
		{
			options.BaseAddress = null;
		}

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => new NetBoxLifecycleSource(Microsoft.Extensions.Options.Options.Create(options)));

		Assert.Contains(setting, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-token", failure.Message, StringComparison.Ordinal);
	}

	internal static NetBoxLifecycleOptions Options(Action<NetBoxLifecycleOptions>? configure = null)
	{
		NetBoxLifecycleOptions options = new() { BaseAddress = new Uri("https://netbox.example.net/"), Token = NetBoxTestData.TOKEN };
		configure?.Invoke(options);
		return options;
	}

	private static HttpResponseMessage Page(params string[] items) =>
		StubNetBoxServer.Json("{\"count\":null,\"next\":null,\"results\":[" + string.Join(',', items) + "]}");

	private NetBoxLifecycleSource Create(Action<NetBoxLifecycleOptions>? configure = null, ListLogger<NetBoxLifecycleSource>? logger = null) =>
		new(Options(configure), _server, _time, logger);

	private async Task<LifecycleListing> ListAsync(Action<NetBoxLifecycleOptions>? options = null, ListLogger<NetBoxLifecycleSource>? logger = null)
	{
		using NetBoxLifecycleSource source = Create(options, logger);
		return await source.ListDetailedAsync(Ct);
	}

	private HttpResponseMessage Slow(int minutes, string fixture)
	{
		_time.Advance(TimeSpan.FromMinutes(minutes));
		return StubNetBoxServer.Fixture(fixture);
	}
}
