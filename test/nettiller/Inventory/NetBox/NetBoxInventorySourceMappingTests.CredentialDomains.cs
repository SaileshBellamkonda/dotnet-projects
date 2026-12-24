// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Where the credential domain of a device comes from: the values of the one field that the options name, and only those that the map lists.
/// </summary>
public sealed partial class NetBoxInventorySourceMappingTests
{
	[Theory]
	[InlineData("role", "edge router")]
	[InlineData("site", "Oslo North")]
	[InlineData("tag", "wan")]
	[InlineData("custom.credential_zone", "DMZ")]
	public async Task ListDetailedAsync_CredentialDomain_ComesFromTheNamedField(string field, string value)
	{
		InventoryListing listing = await ListAsync(options =>
		{
			options.CredentialDomainField = field;
			options.CredentialDomainMap[value] = "branch";
		});

		Assert.Equal("branch", listing.Entries[0].CredentialDomain);
	}

	/// <summary>A selection is answered as a value with its label by NetBox 4.7 and as the value alone by older releases.</summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ListDetailedAsync_CredentialDomainOfACustomField_ReadsBothShapes(bool olderServer)
	{
		if (olderServer)
		{
			_server.Devices = StubNetBoxServer.OffsetPage;
		}

		InventoryListing listing = await ListAsync(options =>
		{
			options.CredentialDomainField = "custom.credential_zone";
			options.CredentialDomainMap["dmz"] = "perimeter";
		});

		Assert.Equal(["perimeter", null], listing.Entries.Select(entry => entry.CredentialDomain));
	}

	/// <summary>A value of another field does not count, even when it is spelled like a key of the map.</summary>
	[Fact]
	public async Task ListDetailedAsync_ValueOfAnotherField_GivesNoCredentialDomain()
	{
		InventoryListing listing = await ListAsync(options =>
		{
			options.CredentialDomainField = "site";
			options.CredentialDomainMap["Edge router"] = "branch";
		});

		Assert.All(listing.Entries, entry => Assert.Null(entry.CredentialDomain));
	}

	[Fact]
	public async Task ListDetailedAsync_TagsOfOneDomain_GiveThatDomain()
	{
		InventoryListing listing = await ListAsync(options =>
		{
			options.CredentialDomainField = "tag";
			options.CredentialDomainMap["core"] = "branch";
			options.CredentialDomainMap["wan"] = "branch";
		});

		Assert.Equal("branch", listing.Entries[0].CredentialDomain);
	}

	/// <summary>Nobody can say which credentials such a device takes, so it is not listed with a guess.</summary>
	[Fact]
	public async Task ListDetailedAsync_TagsOfTwoDomains_SkipTheDevice()
	{
		InventoryListing listing = await ListAsync(options =>
		{
			options.CredentialDomainField = "tag";
			options.CredentialDomainMap["core"] = "branch";
			options.CredentialDomainMap["wan"] = "perimeter";
		});

		Assert.DoesNotContain(listing.Entries, entry => entry.Name == "edge-router-1");
		Assert.Equal(SkippedDeviceReason.InvalidField, listing.SkippedDevices.Single(skipped => skipped.Name == "edge-router-1").Reason);
	}

	/// <summary>A field of a shape that holds no plain value may name anything, so the default credentials are not assumed.</summary>
	[Fact]
	public async Task ListDetailedAsync_CredentialDomainFieldWithoutAPlainValue_SkipsTheDevice()
	{
		_server.Holds(NetBoxTestData.Device(1, "core", customFields: "{ \"zone\": { \"id\": 4, \"display\": \"DMZ\" } }"));

		InventoryListing listing = await ListAsync(options =>
		{
			options.CredentialDomainField = "custom.zone";
			options.CredentialDomainMap["DMZ"] = "perimeter";
		});

		Assert.Empty(listing.Entries);
		Assert.Equal(SkippedDeviceReason.InvalidField, Assert.Single(listing.SkippedDevices).Reason);
	}
}
