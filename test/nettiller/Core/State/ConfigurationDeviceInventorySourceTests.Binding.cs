// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.State;

public sealed partial class ConfigurationDeviceInventorySourceTests
{
	#region Binding

	/// <summary>
	/// Verifies, with the literal values of a configuration, that every member of an entry is bound: the required and the optional fields, the port as a number, and the attributes as text pairs.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithEntriesUnderTheDefaultSection_BindsEveryMember()
	{
		// Arrange
		IConfiguration configuration = Config(
			[
				.. Entry(0, ("Name", "edge-1"), ("Host", "10.0.0.1"), ("Port", "830"), ("DeviceType", "core_router"), ("CredentialDomain", "emea"), ("DeviceKey", "cmdb-77"), ("Attributes:site", "ams"), ("Attributes:rack", "r12")),
				.. Minimal(1, "edge-2", "edge-2.example.net"),
			]);

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource(configuration), Ct);

		// Assert
		Assert.Equal(2, entries.Count);
		Assert.Equal("edge-1", entries[0].Name);
		Assert.Equal("10.0.0.1", entries[0].Host);
		Assert.Equal(830, entries[0].Port);
		Assert.Equal("core_router", entries[0].DeviceType);
		Assert.Equal("emea", entries[0].CredentialDomain);
		Assert.Equal("cmdb-77", entries[0].DeviceKey);
		Assert.Equal(2, entries[0].Attributes.Count);
		Assert.Equal("ams", entries[0].Attributes["site"]);
		Assert.Equal("r12", entries[0].Attributes["rack"]);
		Assert.Equal("edge-2", entries[1].Name);
		Assert.Equal("edge-2.example.net", entries[1].Host);
		Assert.Null(entries[1].Port);
		Assert.Null(entries[1].DeviceType);
		Assert.Null(entries[1].CredentialDomain);
		Assert.Null(entries[1].DeviceKey);
		Assert.Empty(entries[1].Attributes);
	}

	/// <summary>
	/// Verifies that a bound entry converts to the device target that every client call takes.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithABoundEntry_ConvertsToADeviceTarget()
	{
		// Arrange
		IConfiguration configuration = Config(Entry(0, ("Name", "edge-1"), ("Host", "10.0.0.1"), ("Port", "2222"), ("DeviceType", "core_router"), ("DeviceKey", "cmdb-77")));

		// Act
		DeviceTarget target = (await ReadAllAsync(NewSource(configuration), Ct)).Single().ToTarget();

		// Assert
		Assert.Equal("10.0.0.1", target.Host);
		Assert.Equal(2222, target.Port);
		Assert.Equal("core_router", target.DeviceType);
		Assert.Equal("edge-1", target.Name);
		Assert.Equal("cmdb-77", target.DeviceKey);
	}

	/// <summary>
	/// Verifies that the entries come in the order of their indexes and not in the order of their names, and that the member names are matched ignoring case, like the members of an inventory file.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithEntriesOutOfNameOrder_KeepsTheOrderOfTheIndexes_AndMatchesMembersIgnoringCase()
	{
		// Arrange
		IConfiguration configuration = Config(
			[
				.. Entry(2, ("NAME", "mid"), ("HOST", "10.0.0.3"), ("DEVICETYPE", "core_router"), ("credentialdomain", "emea"), ("deviceKEY", "k"), ("PORT", "22"), ("ATTRIBUTES:Site", "ams")),
				.. Minimal(0, "zeta", "10.0.0.1"),
				.. Minimal(1, "alpha", "10.0.0.2"),
			]);

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource(configuration), Ct);

		// Assert
		Assert.Equal(["zeta", "alpha", "mid"], entries.Select(static entry => entry.Name));
		Assert.Equal("core_router", entries[2].DeviceType);
		Assert.Equal("emea", entries[2].CredentialDomain);
		Assert.Equal("k", entries[2].DeviceKey);
		Assert.Equal(22, entries[2].Port);
		Assert.Equal("ams", entries[2].Attributes["Site"]);
	}

	/// <summary>
	/// Verifies that the entries are read from the section of the options and from no other: a section of another path is read when named, and the default section is then ignored.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithACustomSectionPath_ReadsThatSectionOnly()
	{
		// Arrange
		IConfiguration configuration = Config(
			[
				.. Minimal(0, "default-1", "10.0.0.1"),
				("Fleet:Edge:0:Name", "custom-1"),
				("Fleet:Edge:0:Host", "10.9.9.1"),
			]);

		// Act
		List<DeviceInventoryEntry> custom = await ReadAllAsync(NewSource(configuration, sectionPath: "Fleet:Edge"), Ct);
		List<DeviceInventoryEntry> standard = await ReadAllAsync(NewSource(configuration), Ct);

		// Assert
		Assert.Equal("custom-1", Assert.Single(custom).Name);
		Assert.Equal("default-1", Assert.Single(standard).Name);
	}

	/// <summary>
	/// Verifies that a section that is not there, or that holds no value and no entry, is an inventory without entries and not an error.
	/// </summary>
	/// <param name="value">The value of the section itself: nothing, or an empty text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task ListAsync_WithoutEntries_IsAnEmptyInventory(string? value)
	{
		// Arrange
		IConfiguration missing = Config(("Other:Setting", "x"));
		IConfiguration empty = Config(("NetTiller:Inventory", value));

		// Act
		List<DeviceInventoryEntry> fromMissing = await ReadAllAsync(NewSource(missing), Ct);
		List<DeviceInventoryEntry> fromEmpty = await ReadAllAsync(NewSource(empty), Ct);

		// Assert
		Assert.Empty(fromMissing);
		Assert.Empty(fromEmpty);
	}

	/// <summary>
	/// Verifies the values that a port may be written as: digits only, from 1 to 65535.
	/// </summary>
	/// <param name="text">The text of the port.</param>
	/// <param name="expected">The port it means.</param>
	[Theory]
	[InlineData("1", 1)]
	[InlineData("22", 22)]
	[InlineData("0830", 830)]
	[InlineData("65535", 65535)]
	public async Task ListAsync_WithAPort_BindsItAsANumber(string text, int expected)
	{
		// Arrange
		IConfiguration configuration = Config(Entry(0, ("Name", "edge-1"), ("Host", "10.0.0.1"), ("Port", text)));

		// Act
		DeviceInventoryEntry entry = (await ReadAllAsync(NewSource(configuration), Ct)).Single();

		// Assert
		Assert.Equal(expected, entry.Port);
	}

	/// <summary>
	/// Verifies that a member that holds no value (a configuration file with a null) is a member that is not there.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithNullMembers_TreatsThemAsAbsent()
	{
		// Arrange
		IConfiguration configuration = Config(Entry(0, ("Name", "edge-1"), ("Host", "10.0.0.1"), ("Port", null), ("DeviceType", null), ("CredentialDomain", null), ("DeviceKey", null), ("Attributes", null)));

		// Act
		DeviceInventoryEntry entry = (await ReadAllAsync(NewSource(configuration), Ct)).Single();

		// Assert
		Assert.Null(entry.Port);
		Assert.Null(entry.DeviceType);
		Assert.Null(entry.CredentialDomain);
		Assert.Null(entry.DeviceKey);
		Assert.Empty(entry.Attributes);
	}

	/// <summary>
	/// Verifies that the entries come in the numeric order of their indexes and not in the order of the texts of their keys: with eleven entries, the entry 2 is listed before the entry 10.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithElevenEntries_ListsTheEntryTwoBeforeTheEntryTen()
	{
		// Arrange
		IConfiguration configuration = Config([.. Enumerable.Range(0, 11).SelectMany(static index => Minimal(index, $"edge-{index}", $"10.0.0.{index}"))]);

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource(configuration), Ct);

		// Assert
		Assert.Equal(["edge-0", "edge-1", "edge-2", "edge-3", "edge-4", "edge-5", "edge-6", "edge-7", "edge-8", "edge-9", "edge-10"], entries.Select(static entry => entry.Name));
	}

	/// <summary>
	/// Verifies that an attributes member that holds an empty text and no attribute is a member that is not there: an empty text is no value, as an empty text on the section itself is an inventory without entries.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithAnEmptyTextAsTheAttributes_TreatsThemAsAbsent()
	{
		// Arrange
		IConfiguration configuration = Config(Entry(0, ("Name", "edge-1"), ("Host", "10.0.0.1"), ("Attributes", string.Empty)));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => ReadAllAsync(NewSource(configuration), Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that an entry that holds an empty text next to its members (an environment variable that is set but empty, beside the variables of the members) is an entry like any other: an empty text is no value.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithAnEmptyTextOnAnEntryThatHasMembers_TreatsTheTextAsNoValue()
	{
		// Arrange
		IConfiguration configuration = Config([("NetTiller:Inventory:0", string.Empty), .. Minimal(0, "edge-1", "10.0.0.1")]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => ReadAllAsync(NewSource(configuration), Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies, with literals, that an attribute whose key looks like a secret is accepted and keeps its value: the attributes are free text, as in an inventory file, and the source does not look into them.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithASecretLookingAttributeKey_KeepsTheAttributeAsText()
	{
		// Arrange
		IConfiguration configuration = Config(Entry(0, ("Name", "edge-1"), ("Host", "10.0.0.1"), ("Attributes:password", "hunter2-value")));

		// Act
		DeviceInventoryEntry entry = (await ReadAllAsync(NewSource(configuration), Ct)).Single();

		// Assert
		Assert.Equal("hunter2-value", entry.Attributes["password"]);
	}

	/// <summary>
	/// Verifies that the entries that are at the limits are accepted: as many entries as the limit, and a field of exactly the longest length.
	/// </summary>
	[Fact]
	public async Task ListAsync_AtTheLimits_AcceptsTheInventory()
	{
		// Arrange
		string sixteen = new('h', 16);
		IConfiguration configuration = Config(
			[
				.. Entry(0, ("Name", "a"), ("Host", sixteen), ("Attributes:" + sixteen, sixteen)),
				.. Minimal(1, "b", "10.0.0.2"),
			]);

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource(configuration, maxEntries: 2, maxFieldChars: 16), Ct);

		// Assert
		Assert.Equal(2, entries.Count);
		Assert.Equal(sixteen, entries[0].Host);
	}

	#endregion
}
