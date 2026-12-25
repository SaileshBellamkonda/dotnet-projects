// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// Where the credential domain of a device comes from: the values of the one field that the options name, and only those that the map lists.
/// </summary>
public sealed partial class NautobotInventorySourceMappingTests
{
	[Theory]
	[InlineData("role", "edge router")]
	[InlineData("location", "Oslo North")]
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

	/// <summary>A value of another field does not count, even when it is spelled like a key of the map.</summary>
	[Fact]
	public async Task ListDetailedAsync_ValueOfAnotherField_GivesNoCredentialDomain()
	{
		InventoryListing listing = await ListAsync(options =>
		{
			options.CredentialDomainField = "location";
			options.CredentialDomainMap["Edge router"] = "branch";
		});

		Assert.NotEmpty(listing.Entries);
		Assert.All(listing.Entries, entry => Assert.Null(entry.CredentialDomain));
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
		_server.Holds(NautobotTestData.Device(1, "core", customFields: "{ \"zone\": { \"area\": \"DMZ\" } }"));

		InventoryListing listing = await ListAsync(options =>
		{
			options.CredentialDomainField = "custom.zone";
			options.CredentialDomainMap["DMZ"] = "perimeter";
		});

		Assert.Empty(listing.Entries);
		Assert.Equal(SkippedDeviceReason.InvalidField, Assert.Single(listing.SkippedDevices).Reason);
	}
}
