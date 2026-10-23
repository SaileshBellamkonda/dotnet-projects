// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// The JSON half of the tests of <see cref="FileDeviceInventorySource"/>: valid files, empty files, malformed files, files of the wrong shape and entries that are not valid.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FileDeviceInventorySourceTests
{
	#region Valid files

	/// <summary>
	/// Verifies that every member is read, that an entry with a name and a host only has empty optional members, and that the order of the file is kept.
	/// </summary>
	[Fact]
	public async Task ListAsync_Json_ReadsEveryMemberInFileOrder()
	{
		// Arrange
		_ = Write(
			"fleet.json",
			"""
			[
			{ "name": "edge-1", "host": "10.0.0.1", "port": 2222, "deviceType": "cisco_ios", "credentialDomain": "lab", "deviceKey": "cmdb-1", "attributes": { "site": "ams", "rack": "12" } },
			{ "name": "edge-2", "host": "edge-2.example.net" }
			]
			""");

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource("fleet.json"), Ct);

		// Assert
		Assert.Equal(2, entries.Count);
		Assert.Equal(
			new DeviceInventoryEntry
			{
				Name = "edge-1",
				Host = "10.0.0.1",
				Port = 2222,
				DeviceType = "cisco_ios",
				CredentialDomain = "lab",
				DeviceKey = "cmdb-1",
				Attributes = new Dictionary<string, string> { ["site"] = "ams", ["rack"] = "12" },
			},
			entries[0]);
		Assert.Equal(new DeviceInventoryEntry { Name = "edge-2", Host = "edge-2.example.net" }, entries[1]);
		Assert.Equal(new DeviceTarget("10.0.0.1", 2222, "cisco_ios", "edge-1", null, "cmdb-1"), entries[0].ToTarget());
	}

	/// <summary>
	/// Verifies that member names are matched ignoring case and that a null optional member is the same as a missing one.
	/// </summary>
	[Fact]
	public async Task ListAsync_Json_MatchesMemberNamesIgnoringCase_AndTakesNullAsMissing()
	{
		// Arrange
		_ = Write("fleet.json", """[{"NAME":"a","Host":"h","PORT":null,"devicetype":null,"CredentialDomain":null,"deviceKEY":null,"Attributes":null},{"name":"b","host":"h","attributes":{}}]""");

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource("fleet.json"), Ct);

		// Assert
		Assert.Equal([new DeviceInventoryEntry { Name = "a", Host = "h" }, new DeviceInventoryEntry { Name = "b", Host = "h" }], entries);
	}

	/// <summary>
	/// Verifies that text with escapes and non-ASCII characters is read as it is, and that a byte order mark in front of the file is ignored.
	/// </summary>
	[Fact]
	public async Task ListAsync_Json_ReadsEscapesAndANonAsciiTextAfterAByteOrderMark()
	{
		// Arrange
		byte[] bom = [0xEF, 0xBB, 0xBF];
		byte[] body = _utf8.GetBytes("""[{"name":"Zürich \"core\"","host":"h","attributes":{"note":"line1\nline2"}}]""");
		_ = WriteBytes("fleet.json", [.. bom, .. body]);

		// Act
		DeviceInventoryEntry entry = Assert.Single(await ReadAllAsync(NewSource("fleet.json"), Ct));

		// Assert
		Assert.Equal("Zürich \"core\"", entry.Name);
		Assert.Equal("line1\nline2", entry.Attributes["note"]);
	}

	/// <summary>
	/// Verifies that an escaped surrogate pair is read as the one character it stands for, so that the check for a surrogate that has no partner refuses nothing that is valid.
	/// </summary>
	[Fact]
	public async Task ListAsync_Json_ReadsAnEscapedSurrogatePair()
	{
		// Arrange
		_ = Write("fleet.json", """[{"name":"edge-\ud83d\ude00","host":"h","attributes":{"mood":"\ud83d\ude00"}}]""");

		// Act
		DeviceInventoryEntry entry = Assert.Single(await ReadAllAsync(NewSource("fleet.json"), Ct));

		// Assert
		Assert.Equal("edge-\U0001F600", entry.Name);
		Assert.Equal("\U0001F600", entry.Attributes["mood"]);
	}

	#endregion

	#region Empty files

	/// <summary>
	/// Verifies that a file with nothing in it, with white space only, with a byte order mark only, or with an empty list is an inventory without entries.
	/// </summary>
	/// <param name="content">The bytes of the file as text; <c>BOM</c> stands for a byte order mark.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" \r\n\t ")]
	[InlineData("BOM")]
	[InlineData("BOM \n")]
	[InlineData("[]")]
	[InlineData(" [ ] ")]
	public async Task ListAsync_Json_WithNoEntries_ListsNothing(string content)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(content);
		byte[] bytes = content.StartsWith("BOM", StringComparison.Ordinal) ? [0xEF, 0xBB, 0xBF, .. _utf8.GetBytes(content[3..])] : _utf8.GetBytes(content);
		_ = WriteBytes("fleet.json", bytes);

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource("fleet.json"), Ct);

		// Assert
		Assert.Empty(entries);
	}

	#endregion

	#region Malformed files

	/// <summary>
	/// Verifies that text that is not JSON, and JSON that does not parse as the format allows (a trailing comma, a comment, trailing text, a repeated member in the same or in another letter case, a string with an escaped
	/// surrogate that has no partner, nesting that is too deep), is refused with one fixed text that quotes nothing and keeps no inner exception.
	/// </summary>
	/// <param name="content">The content of the file.</param>
	[Theory]
	[InlineData("this is not json SECRET-TOKEN")]
	[InlineData("""[{"name":"a","host":"SECRET-TOKEN",""")]
	[InlineData("""[{"name":"a","host":"h"},]""")]
	[InlineData("""[{"name":"a","host":"h"}] SECRET-TOKEN""")]
	[InlineData("""[/* SECRET-TOKEN */{"name":"a","host":"h"}]""")]
	[InlineData("""[{"name":"a","name":"SECRET-TOKEN","host":"h"}]""")]
	[InlineData("""[{"name":"a","host":"h","attributes":{"k":"1","k":"SECRET-TOKEN"}}]""")]
	[InlineData("""[{"name":"a","host":"h","HOST":"SECRET-TOKEN"}]""")]
	[InlineData("""[{"NAME":"a","name":"SECRET-TOKEN","host":"h"}]""")]
	[InlineData("""[{"name":"a","host":"h","attributes":{},"Attributes":{"k":"SECRET-TOKEN"}}]""")]
	[InlineData("""[{"name":"a","host":"h","attributes":{"k":"1"},"ATTRIBUTES":{"k":"SECRET-TOKEN"}}]""")]
	[InlineData("""[{"name":"a","host":"h","attributes":null,"Attributes":null}]""")]
	[InlineData("""[{"name":"\ud800","host":"h"}]""")]
	[InlineData("""[{"name":"\udc00","host":"h"}]""")]
	[InlineData("""[{"name":"a\ud800x","host":"h"}]""")]
	[InlineData("""[{"name":"a","host":"h","\ud800":"SECRET-TOKEN"}]""")]
	[InlineData("""[{"name":"a","host":"h","attributes":{"k":"\ud800"}}]""")]
	[InlineData("""[{"name":"a","host":"h","attributes":{"\ud800":"SECRET-TOKEN"}}]""")]
	[InlineData("""[[[[[["SECRET-TOKEN"]]]]]]""")]
	[InlineData("""[{"name":"a","host":"h","attributes":{"k":{"x":"SECRET-TOKEN"}}}]""")]
	public async Task ListAsync_Json_WithMalformedText_IsRefusedWithFixedText(string content)
	{
		// Arrange
		_ = Write("fleet.json", content);

		// Act and Assert
		await AssertRefusedAsync<InvalidDataException>(NewSource("fleet.json"), FileDeviceInventorySource.NOT_VALID_JSON_MESSAGE, "SECRET-TOKEN");
	}

	/// <summary>
	/// Verifies that bytes that are not UTF-8 are refused as malformed.
	/// </summary>
	[Fact]
	public async Task ListAsync_Json_WithBytesThatAreNotUtf8_IsRefusedWithFixedText()
	{
		// Arrange
		_ = WriteBytes("fleet.json", [.. _utf8.GetBytes("""[{"name":"a","host":"h-"""), 0xFF, 0xFE, .. _utf8.GetBytes("\"}]")]);

		// Act and Assert
		await AssertRefusedAsync<InvalidDataException>(NewSource("fleet.json"), FileDeviceInventorySource.NOT_VALID_JSON_MESSAGE);
	}

	#endregion

	#region Wrong shape

	/// <summary>
	/// Verifies that JSON that is not a list of objects with the members of the format is refused with one fixed text: a top level that is not a list, an entry that is not an object, a member that is not part of the format (a secret must not be put in a file by mistake), and members of the wrong type.
	/// </summary>
	/// <param name="content">The content of the file.</param>
	[Theory]
	[InlineData("""{"name":"a","host":"SECRET-TOKEN"}""")]
	[InlineData("\"SECRET-TOKEN\"")]
	[InlineData("""[1]""")]
	[InlineData("""[["SECRET-TOKEN"]]""")]
	[InlineData("""[{"name":"a","host":"h","password":"SECRET-TOKEN"}]""")]
	[InlineData("""[{"name":"a","host":"h","Password":"SECRET-TOKEN"}]""")]
	[InlineData("""[{"name":1,"host":"h"}]""")]
	[InlineData("""[{"name":"a","host":["SECRET-TOKEN"]}]""")]
	[InlineData("""[{"name":"a","host":"h","port":"22"}]""")]
	[InlineData("""[{"name":"a","host":"h","attributes":["SECRET-TOKEN"]}]""")]
	[InlineData("""[{"name":"a","host":"h","attributes":{"k":1}}]""")]
	[InlineData("""[{"name":"a","host":"h","attributes":{"k":null}}]""")]
	public async Task ListAsync_Json_WithTheWrongShape_IsRefusedWithFixedText(string content)
	{
		// Arrange
		_ = Write("fleet.json", content);

		// Act and Assert
		await AssertRefusedAsync<InvalidDataException>(NewSource("fleet.json"), FileDeviceInventorySource.WRONG_SHAPE_MESSAGE, "SECRET-TOKEN", "password", "Password");
	}

	#endregion

	#region Entries that are not valid

	/// <summary>
	/// Verifies that an entry that cannot be a device target is refused with one fixed text: a missing or blank name or host, a port outside 1 to 65535 or not a whole number, a control character in an identifying field, a blank type or domain, a device key that is blank or too long, and an attribute without a name.
	/// </summary>
	/// <param name="content">The content of the file.</param>
	[Theory]
	[InlineData("""[{"host":"h"}]""")]
	[InlineData("""[{"name":null,"host":"h"}]""")]
	[InlineData("""[{"name":" ","host":"h"}]""")]
	[InlineData("""[{"name":" a","host":"h"}]""")]
	[InlineData("""[{"name":"a","host":"h "}]""")]
	[InlineData("""[{"name":"a"}]""")]
	[InlineData("""[{"name":"a","host":""}]""")]
	[InlineData("""[{"name":"a","host":"h","port":0}]""")]
	[InlineData("""[{"name":"a","host":"h","port":65536}]""")]
	[InlineData("""[{"name":"a","host":"h","port":-1}]""")]
	[InlineData("""[{"name":"a","host":"h","port":22.5}]""")]
	[InlineData("""[{"name":"a","host":"h","port":99999999999}]""")]
	[InlineData("""[{"name":"a\nb","host":"h"}]""")]
	[InlineData("""[{"name":"a","host":"h\r\n"}]""")]
	[InlineData("""[{"name":"a\u2028b","host":"h"}]""")]
	[InlineData("""[{"name":"a","host":"h\u2029x"}]""")]
	[InlineData("""[{"name":"a","host":"h","deviceType":"cisco\u2028ios"}]""")]
	[InlineData("""[{"name":"a","host":"h","credentialDomain":"la\u2029b"}]""")]
	[InlineData("""[{"name":"a","host":"h","deviceKey":"cmdb\u20281"}]""")]
	[InlineData("""[{"name":"a","host":"h","deviceType":" "}]""")]
	[InlineData("""[{"name":"a","host":"h","credentialDomain":"la\tb"}]""")]
	[InlineData("""[{"name":"a","host":"h","deviceKey":"  "}]""")]
	[InlineData("""[{"name":"a","host":"h","attributes":{"":"v"}}]""")]
	[InlineData("""[{"name":"a","host":"h","attributes":{"k\n":"v"}}]""")]
	public async Task ListAsync_Json_WithAnEntryThatIsNotValid_IsRefusedWithFixedText(string content)
	{
		// Arrange
		_ = Write("fleet.json", content);

		// Act and Assert
		await AssertRefusedAsync<InvalidDataException>(NewSource("fleet.json"), FileDeviceInventorySource.ENTRY_INVALID_MESSAGE);
	}

	/// <summary>
	/// Verifies that a device key over the longest length a device target takes is refused, though it is shorter than the limit of a field.
	/// </summary>
	[Fact]
	public async Task ListAsync_Json_WithADeviceKeyOverTheLimitOfATarget_IsRefusedWithFixedText()
	{
		// Arrange
		_ = Write("fleet.json", $$"""[{"name":"a","host":"h","deviceKey":"{{new string('k', 513)}}"}]""");

		// Act and Assert
		await AssertRefusedAsync<InvalidDataException>(NewSource("fleet.json"), FileDeviceInventorySource.ENTRY_INVALID_MESSAGE);
	}

	/// <summary>
	/// Verifies that two entries with one name are refused, whatever the case, and that the message quotes no name.
	/// </summary>
	[Fact]
	public async Task ListAsync_Json_WithTwoEntriesOfOneName_IsRefusedWithFixedText()
	{
		// Arrange
		_ = Write("fleet.json", """[{"name":"Edge-SECRET","host":"h1"},{"name":"edge-secret","host":"h2"}]""");

		// Act and Assert
		await AssertRefusedAsync<InvalidDataException>(NewSource("fleet.json"), FileDeviceInventorySource.DUPLICATE_NAME_MESSAGE, "SECRET", "secret");
	}

	#endregion
}
