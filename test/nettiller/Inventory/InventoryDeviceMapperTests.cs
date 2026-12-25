// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// How a device of any server becomes an entry, or is skipped with its reason.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InventoryDeviceMapperTests
{
	[Fact]
	public void Map_ADevice_GivesAnEntryWithEverythingThatIsKnownOfIt()
	{
		Sample options = Options();
		options.PlatformMap["os"] = "cisco_xe";
		options.IncludedCustomFields.Add("team");
		options.PortCustomField = "port";
		options.CredentialDomainField = "building";
		options.CredentialDomainMap["north"] = "branch";

		InventoryListing listing = Map(options, Device("1", "sw1") with
		{
			Manufacturer = "Cisco",
			Model = "ISR",
			PartNumber = "ISR/K9",
			SerialNumber = "SN",
			Platform = "OS",
			DefaultDeviceType = "other",
			Role = "Edge",
			Site = "North",
			Tags = ["a", null, string.Empty, "b"],
			CustomFields = Fields("{\"team\":\"netops\",\"port\":2222,\"secret\":\"x\"}"),
		});

		Assert.Equal(
			new DeviceInventoryEntry
			{
				Name = "sw1",
				Host = "192.0.2.1",
				Port = 2222,
				DeviceType = "cisco_xe",
				CredentialDomain = "branch",
				DeviceKey = "sample:sample:1",
				Attributes = new Dictionary<string, string>(StringComparer.Ordinal)
				{
					[DeviceInventoryAttributes.MANUFACTURER] = "Cisco",
					[DeviceInventoryAttributes.MODEL] = "ISR",
					[DeviceInventoryAttributes.PART_NUMBER] = "ISR/K9",
					[DeviceInventoryAttributes.SERIAL_NUMBER] = "SN",
					[DeviceInventoryAttributes.PLATFORM] = "OS",
					[DeviceInventoryAttributes.ROLE] = "Edge",
					[DeviceInventoryAttributes.SITE] = "North",
					[DeviceInventoryAttributes.TAGS] = "a,b",
					[DeviceInventoryAttributes.STATUS] = "Active",
					[DeviceInventoryAttributes.CUSTOM_PREFIX + "team"] = "netops",
				},
			},
			Assert.Single(listing.Entries));
		Assert.Empty(listing.SkippedDevices);
	}

	[Theory]
	[InlineData(null, "server_type", "server_type")]
	[InlineData("unmapped", " ", null)]
	[InlineData("unmapped", null, null)]
	public void Map_APlatformWithoutAnEntryInTheMap_GivesWhatTheServerSays(string? platform, string? serverType, string? expected)
	{
		InventoryListing listing = Map(Options(), Device("1", "sw1") with { Platform = platform, DefaultDeviceType = serverType });

		Assert.Equal(expected, Assert.Single(listing.Entries).DeviceType);
	}

	// The default status filter and each reason that comes from the list as a whole. A skipped device keeps what says which hardware it is.
	[Fact]
	public void Map_DevicesThatAreNotListed_ReportsEachWithItsReason()
	{
		InventoryListing listing = Map(
			Options(),
			Device("1", "core"),
			Device("2", "CORE"),
			Device("3", "lab") with { Status = "planned", Manufacturer = "Cisco", PartNumber = "P" },
			Device("4", null),
			Device("5", "broken") with { IsUnreadable = true, Model = "M" },
			Device("6", "kept"),
			Device("6", "kept"),
			Device("7", "kept-without-status") with { Status = null });

		Assert.Equal("kept", Assert.Single(listing.Entries).Name);
		Assert.Equal(
			[
				("sample:sample:3", SkippedDeviceReason.StatusExcluded),
				("sample:sample:4", SkippedDeviceReason.MissingName),
				("sample:sample:5", SkippedDeviceReason.Unreadable),
				("sample:sample:7", SkippedDeviceReason.StatusExcluded),
				("sample:sample:1", SkippedDeviceReason.DuplicateName),
				("sample:sample:2", SkippedDeviceReason.DuplicateName),
			],
			listing.SkippedDevices.Select(static skipped => (skipped.DeviceKey!, skipped.Reason)));
		Assert.Equal("Cisco", listing.SkippedDevices[0].Attributes[DeviceInventoryAttributes.MANUFACTURER]);
		Assert.Equal("M", listing.SkippedDevices[2].Attributes[DeviceInventoryAttributes.MODEL]);
	}

	// The lifecycle report matches by part number first, so a device keeps it whatever keeps it off the list.
	[Theory]
	[InlineData("planned", "sw1", "192.0.2.1", SkippedDeviceReason.StatusExcluded)]
	[InlineData("Active", null, "192.0.2.1", SkippedDeviceReason.MissingName)]
	[InlineData("Active", "sw1", null, SkippedDeviceReason.MissingAddress)]
	public void Map_ASkippedDevice_KeepsItsPartNumber(string status, string? name, string? address, SkippedDeviceReason reason)
	{
		InventoryListing listing = Map(Options(), Device("1", name) with { Status = status, PrimaryIPv4 = address, PartNumber = "ISR/K9" });

		SkippedDevice skipped = Assert.Single(listing.SkippedDevices);
		Assert.Equal((reason, "ISR/K9"), (skipped.Reason, skipped.Attributes.GetValueOrDefault(DeviceInventoryAttributes.PART_NUMBER)));
	}

	// The id goes into the key of the device, so a blank one, which devices would share, and one that the field rules refuse are no id at all.
	[Theory]
	[InlineData("bad\u0007id", "Active")]
	[InlineData("bad\u2028id", "Active")]
	[InlineData("bad\nid", "planned")]
	[InlineData("", "Active")]
	[InlineData("   ", "Active")]
	[InlineData(null, "Active")]
	public void Map_AnIdThatCannotGoIntoAKey_SkipsTheDeviceAsUnreadable(string? id, string status)
	{
		// Without an id in the data the case is one of an id that is too long to be written out there.
		id ??= new string('1', InventoryFieldRules.MAX_FIELD_CHARS + 1);
		InventoryDevice device = Device(id, "sw1") with { Status = status };

		InventoryListing listing = Map(Options(), device, device with { Name = "sw2" });

		Assert.Empty(listing.Entries);
		Assert.Equal(
			[("sw1", null, SkippedDeviceReason.Unreadable), ("sw2", null, SkippedDeviceReason.Unreadable)],
			listing.SkippedDevices.Select(static skipped => (skipped.Name!, skipped.DeviceKey, skipped.Reason)));
	}

	[Fact]
	public void Map_AStatusFilter_ListsTheStatusesAskedForIgnoringCase()
	{
		InventoryListing listing = new InventoryDeviceMapper(Options(), "sample", ["Planned"]).Map([Device("1", "a"), Device("2", "b") with { Status = "planned" }]);

		Assert.Equal("b", Assert.Single(listing.Entries).Name);
	}

	[Theory]
	[InlineData(InventoryHostSource.PrimaryIPv4, "192.0.2.1")]
	[InlineData(InventoryHostSource.PrimaryIPv6, "2001:db8::1")]
	[InlineData(InventoryHostSource.Name, "sw1")]
	public void Map_AHostSource_DecidesWhatTheHostIs(InventoryHostSource hostSource, string expected)
	{
		Sample options = Options();
		options.HostSource = hostSource;

		InventoryListing listing = Map(options, Device("1", "sw1") with { PrimaryIPv6 = "2001:0DB8::0001/64" });

		Assert.Equal(expected, Assert.Single(listing.Entries).Host);
	}

	[Theory]
	[InlineData("bad\u0007name", "192.0.2.1/24", null, SkippedDeviceReason.InvalidField)]
	[InlineData("sw1", null, null, SkippedDeviceReason.MissingAddress)]
	[InlineData("sw1", "not-an-address", null, SkippedDeviceReason.MissingAddress)]
	[InlineData("sw1", "198.51.100.1/24", null, SkippedDeviceReason.HostNotAllowed)]
	[InlineData("sw1", "192.0.2.1/24", "bad\u0007type", SkippedDeviceReason.InvalidField)]
	public void Map_ADeviceThatCannotBeAnEntry_SkipsIt(string name, string? address, string? serverType, SkippedDeviceReason reason)
	{
		Sample options = Options();
		options.AllowAnyHost = false;
		options.AllowedHosts.Add("192.0.2.0/24");

		InventoryListing listing = Map(options, Device("1", name) with { PrimaryIPv4 = address, DefaultDeviceType = serverType });

		Assert.Empty(listing.Entries);
		Assert.Equal(reason, Assert.Single(listing.SkippedDevices).Reason);
	}

	[Theory]
	[InlineData("role", "edge", "branch")]
	[InlineData("building", "North", "branch")]
	[InlineData("tag", "b", "branch")]
	[InlineData("custom.zone", "DMZ", "branch")]
	[InlineData("custom.other", "DMZ", null)]
	[InlineData("role", "North", null)]
	public void Map_ACredentialDomainField_GivesTheDomainOfItsValue(string field, string value, string? expected)
	{
		Sample options = Options();
		options.CredentialDomainField = field;
		options.CredentialDomainMap[value] = "branch";

		InventoryListing listing = Map(options, Device("1", "sw1") with { Role = "Edge", Site = "North", Tags = ["a", "b"], CustomFields = Fields("{\"zone\":\"dmz\"}") });

		Assert.Equal(expected, Assert.Single(listing.Entries).CredentialDomain);
	}

	// Nobody can say which credentials such a device takes, so it is not listed with a guess.
	[Theory]
	[InlineData("tag")]
	[InlineData("custom.zone")]
	public void Map_ACredentialDomainThatCannotBeTold_SkipsTheDevice(string field)
	{
		Sample options = Options();
		options.CredentialDomainField = field;
		options.CredentialDomainMap["a"] = "branch";
		options.CredentialDomainMap["b"] = "perimeter";

		InventoryListing listing = Map(options, Device("1", "sw1") with { Tags = ["a", "b"], CustomFields = Fields("{\"zone\":{\"id\":4}}") });

		Assert.Equal(SkippedDeviceReason.InvalidField, Assert.Single(listing.SkippedDevices).Reason);
	}

	[Theory]
	[InlineData("site")]
	[InlineData("custom. ")]
	[InlineData("nothing")]
	public void Constructor_WithAWrongSetting_Throws(string field)
	{
		Sample options = Options();
		options.CredentialDomainField = field;
		options.CredentialDomainMap["a"] = "branch";

		ArgumentException failure = Assert.Throws<ArgumentException>(() => new InventoryDeviceMapper(options, "sample", []));

		Assert.Contains("CredentialDomainField must be role, building, tag or custom.", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void CheckDeviceSettings_OfSettingsThatAreWrong_NamesEach()
	{
		Sample options = Options();
		options.PlatformMap["os"] = " ";
		options.CredentialDomainMap["a"] = string.Empty;
		options.HostSource = (InventoryHostSource)99;
		options.IncludedCustomFields.Add(" ");
		options.PortCustomField = " ";
		options.AllowAnyHost = false;
		List<string> failures = [];

		options.CheckDeviceSettings(failures);

		Assert.Equal(7, failures.Count);
		foreach (string setting in (string[])["PlatformMap", "CredentialDomainMap", "CredentialDomainField", "HostSource", "IncludedCustomFields", "PortCustomField", "AllowedHosts"])
		{
			Assert.Contains(failures, failure => failure.Contains(setting, StringComparison.Ordinal));
		}
	}

	[Theory]
	[InlineData("{\"name\":\"sw1\",\"value\":1}", "sw1", false)]
	[InlineData("{\"name\":\"sw1\",\"value\":\"x\"}", "sw1", true)]
	[InlineData("{\"name\":\"sw1\",\"value\":0}", "sw1", true)]
	[InlineData("{\"name\":5,\"value\":\"x\"}", null, true)]
	[InlineData("7", null, true)]
	public void Read_AnItem_GivesTheDeviceOrSaysThatItCannotBeRead(string json, string? name, bool unreadable)
	{
		using JsonDocument item = JsonDocument.Parse(json);

		InventoryDevice device = InventoryDevice.Read(
			item.RootElement,
			(JsonTypeInfo<Dictionary<string, object>>)JsonSerializerOptions.Default.GetTypeInfo(typeof(Dictionary<string, object>)),
			"9",
			static members => members["value"] is JsonElement { ValueKind: JsonValueKind.Number } value && value.GetInt32() > 0 ? Device("1", "sw1") : null);

		Assert.Equal((unreadable ? "9" : "1", name, unreadable), (device.Id, device.Name, device.IsUnreadable));
	}

	private static Sample Options() => new() { BaseAddress = new Uri("https://inventory.example/"), Token = "t", AllowAnyHost = true };

	private static InventoryDevice Device(string id, string? name) => new() { Id = id, Name = name, Status = "Active", PrimaryIPv4 = "192.0.2.1/24" };

	private static InventoryListing Map(Sample options, params InventoryDevice[] devices) => new InventoryDeviceMapper(options, "sample", []).Map(devices);

	private static Dictionary<string, JsonElement> Fields(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		return document.RootElement.EnumerateObject().ToDictionary(static member => member.Name, static member => member.Value.Clone(), StringComparer.Ordinal);
	}

	// A server that calls its sites buildings.
	private sealed class Sample() : InventoryDeviceOptions("sample", "building");
}
