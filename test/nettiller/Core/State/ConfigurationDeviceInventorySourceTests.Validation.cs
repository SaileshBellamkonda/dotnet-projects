// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.State;

public sealed partial class ConfigurationDeviceInventorySourceTests
{
	#region Shape

	/// <summary>
	/// Verifies that a member that is not part of the format refuses the whole inventory with the fixed text of the wrong shape, and that no member name and no value reaches the message. The names are the ones a secret is
	/// usually put under: the format has no place for a password, a key or a token, so each of them is an error and is never read.
	/// </summary>
	/// <param name="member">The name of the member.</param>
	[Theory]
	[InlineData("Password")]
	[InlineData("password")]
	[InlineData("Secret")]
	[InlineData("Token")]
	[InlineData("PrivateKey")]
	[InlineData("EnablePassword")]
	[InlineData("Passphrase")]
	[InlineData("ApiKey")]
	[InlineData("Community")]
	[InlineData("Username")]
	[InlineData("Unknown")]
	public async Task ListAsync_WithAMemberOutsideTheFormat_RefusesTheWholeInventory(string member)
	{
		// Arrange
		IConfiguration configuration = Config([.. Minimal(0, "edge-1", "10.0.0.1"), .. Minimal(1, "edge-2", "10.0.0.2"), .. Entry(2, ("Name", "edge-3"), ("Host", "10.0.0.3"), (member, "hunter2-value"))]);

		// Act and Assert
		await AssertRefusedAsync(configuration, WRONG_SHAPE, mustNotAppear: [member, "hunter2-value", "edge-3"]);
	}

	/// <summary>
	/// Verifies that a secret put under a member that has a section of its own is refused as well, without the section being read.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithASecretSection_RefusesTheWholeInventory()
	{
		// Arrange
		IConfiguration configuration = Config([.. Minimal(0, "edge-1", "10.0.0.1"), .. Entry(0, ("Credentials:Password", "hunter2-value"), ("Credentials:User", "admin"))]);

		// Act and Assert
		await AssertRefusedAsync(configuration, WRONG_SHAPE, mustNotAppear: ["Credentials", "hunter2-value", "admin"]);
	}

	/// <summary>
	/// Verifies that the value of a member outside the format is never read, so that a secret is not even fetched from a provider (a vault, say) before it is refused: the provider records every key it is asked for, the first entry is
	/// read (so the recording works), and the key of the secret is not among them. The secret is put at the top of the section, among the members of an entry, and under a member that has a section of its own.
	/// </summary>
	/// <param name="secretKey">The full key of the value that is put into the section.</param>
	/// <param name="neverRequested">The key that the provider must not be asked for.</param>
	[Theory]
	[InlineData("NetTiller:Inventory:Password", "NetTiller:Inventory:Password")]
	[InlineData("NetTiller:Inventory:1:Password", "NetTiller:Inventory:1:Password")]
	[InlineData("NetTiller:Inventory:1:Credentials:Password", "NetTiller:Inventory:1:Credentials")]
	public async Task ListAsync_WithASecretOutsideTheFormat_NeverAsksForItsValue(string secretKey, string neverRequested)
	{
		// Arrange
		RecordingProvider provider = new([.. Minimal(0, "edge-1", "10.0.0.1"), .. Entry(1, ("Name", "edge-2"), ("Host", "10.0.0.2")), (secretKey, "hunter2-value")]);
		IConfigurationRoot root = new ConfigurationBuilder().Add(provider).Build();

		// Act
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAllAsync(NewSource(root), Ct));

		// Assert
		Assert.Contains("NetTiller:Inventory:0:Name", provider.Requested);
		Assert.DoesNotContain(neverRequested, provider.Requested, StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies the shapes of the section that are not an array of entries, each with the fixed text of the wrong shape: a value on the section itself, an entry that is a text, and an entry under a key that is not an index.
	/// </summary>
	/// <param name="key">The full key of the configuration value.</param>
	[Theory]
	[InlineData("NetTiller:Inventory")]
	[InlineData("NetTiller:Inventory:0")]
	[InlineData("NetTiller:Inventory:edge-1:Name")]
	[InlineData("NetTiller:Inventory:Devices:0:Name")]
	[InlineData("NetTiller:Inventory:-1:Name")]
	[InlineData("NetTiller:Inventory:")]
	[InlineData("NetTiller:Inventory:99999999999:Name")]
	public async Task ListAsync_WithASectionThatIsNotAnArrayOfEntries_RefusesTheWholeInventory(string key)
	{
		// Arrange
		IConfiguration configuration = Config((key, "edge-1"));

		// Act and Assert
		await AssertRefusedAsync(configuration, WRONG_SHAPE, mustNotAppear: ["edge-1", "Devices"]);
	}

	/// <summary>
	/// Verifies that a member that holds a section where a text is expected, and an attribute that is not a text, are refused with the fixed text of the wrong shape.
	/// </summary>
	/// <param name="member">The key of the value below the entry.</param>
	/// <param name="value">The value.</param>
	[Theory]
	[InlineData("Host:Extra", "x")]
	[InlineData("Name:Extra", "x")]
	[InlineData("Port:Extra", "1")]
	[InlineData("DeviceType:Extra", "x")]
	[InlineData("Attributes", "scalar")]
	[InlineData("Attributes:site:deep", "x")]
	[InlineData("Attributes:site", null)]
	public async Task ListAsync_WithAMemberOfTheWrongShape_RefusesTheWholeInventory(string member, string? value)
	{
		// Arrange
		IConfiguration configuration = Config([.. Minimal(0, "edge-1", "10.0.0.1"), .. Entry(0, (member, value))]);

		// Act and Assert
		await AssertRefusedAsync(configuration, WRONG_SHAPE, mustNotAppear: ["scalar", "deep", "Extra"]);
	}

	/// <summary>
	/// Verifies that an attribute that holds a value and members of its own is refused, as is a text field that does, whichever of the two the configuration lists first.
	/// </summary>
	/// <param name="member">The key of the member that holds both a value and a member of its own.</param>
	[Theory]
	[InlineData("Attributes:site")]
	[InlineData("Name")]
	public async Task ListAsync_WithAMemberThatHoldsAValueAndMembers_RefusesTheWholeInventory(string member)
	{
		// Arrange
		IConfiguration configuration = Config(Entry(0, ("Host", "10.0.0.1"), (member, "ams"), (member + ":deep", "nested")));

		// Act and Assert
		await AssertRefusedAsync(configuration, WRONG_SHAPE, mustNotAppear: ["nested", "deep"]);
	}

	/// <summary>
	/// Verifies that a name that appears twice, ignoring case, refuses the whole inventory with the fixed text of the duplicate.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithTheSameNameTwice_RefusesTheWholeInventory()
	{
		// Arrange
		IConfiguration configuration = Config([.. Minimal(0, "Edge-1", "10.0.0.1"), .. Minimal(1, "edge-1", "10.0.0.2")]);

		// Act and Assert
		await AssertRefusedAsync(configuration, DUPLICATE_NAME, mustNotAppear: ["Edge-1", "edge-1"]);
	}

	#endregion

	#region Invalid entries

	/// <summary>
	/// Verifies that an entry that could not become a device target refuses the whole inventory with the fixed text of an invalid entry, and that the message quotes none of the values.
	/// </summary>
	/// <param name="name">The name, or nothing.</param>
	/// <param name="host">The host, or nothing.</param>
	/// <param name="port">The port as written, or nothing.</param>
	[Theory]
	[InlineData(null, "10.0.0.1", null)]
	[InlineData("edge-1", null, null)]
	[InlineData("", "10.0.0.1", null)]
	[InlineData("edge-1", "   ", null)]
	[InlineData(" edge-1", "10.0.0.1", null)]
	[InlineData("edge-1", "10.0.0.1 ", null)]
	[InlineData("edge\t1", "10.0.0.1", null)]
	[InlineData("edge-1", "10.0.0.1\u2028x", null)]
	[InlineData("edge-1", "10.0.0.1", "0")]
	[InlineData("edge-1", "10.0.0.1", "65536")]
	[InlineData("edge-1", "10.0.0.1", "abc")]
	[InlineData("edge-1", "10.0.0.1", "-1")]
	[InlineData("edge-1", "10.0.0.1", "+22")]
	[InlineData("edge-1", "10.0.0.1", " 22")]
	[InlineData("edge-1", "10.0.0.1", "1.5")]
	[InlineData("edge-1", "10.0.0.1", "")]
	[InlineData("edge-1", "10.0.0.1", "99999999999")]
	public async Task ListAsync_WithAnEntryThatIsNotValid_RefusesTheWholeInventory(string? name, string? host, string? port)
	{
		// Arrange
		IConfiguration configuration = Config(Entry(0, ("Name", name), ("Host", host), ("Port", port)));

		// Act and Assert
		await AssertRefusedAsync(configuration, ENTRY_INVALID, mustNotAppear: ["edge", "10.0.0.1", "99999999999"]);
	}

	/// <summary>
	/// Verifies that a device key of more than 512 characters is refused, and one of exactly 512 is accepted.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithADeviceKeyOverFiveHundredTwelveCharacters_RefusesTheWholeInventory()
	{
		// Arrange
		IConfiguration atLimit = Config(Entry(0, ("Name", "edge-1"), ("Host", "10.0.0.1"), ("DeviceKey", new string('k', 512))));
		IConfiguration overLimit = Config(Entry(0, ("Name", "edge-1"), ("Host", "10.0.0.1"), ("DeviceKey", new string('k', 513))));

		// Act
		List<DeviceInventoryEntry> accepted = await ReadAllAsync(NewSource(atLimit, maxFieldChars: 1024), Ct);

		// Assert
		Assert.Equal(512, Assert.Single(accepted).DeviceKey?.Length);
		await AssertRefusedAsync(overLimit, ENTRY_INVALID, maxFieldChars: 1024, mustNotAppear: ["kkkk"]);
	}

	/// <summary>
	/// Verifies that an attribute key that holds a control character is refused with the fixed text of an invalid entry.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithAnAttributeKeyThatHoldsAControlCharacter_RefusesTheWholeInventory()
	{
		// Arrange
		IConfiguration configuration = Config([.. Minimal(0, "edge-1", "10.0.0.1"), .. Entry(0, ("Attributes:si\nte", "ams"))]);

		// Act and Assert
		await AssertRefusedAsync(configuration, ENTRY_INVALID, mustNotAppear: ["ams"]);
	}

	/// <summary>
	/// Verifies that a section with more entries than the limit is refused with the fixed text of the entry limit, and that the entries are not read first: the extra entry is not even valid.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithMoreEntriesThanTheLimit_RefusesTheWholeInventory()
	{
		// Arrange
		IConfiguration configuration = Config([.. Minimal(0, "a", "10.0.0.1"), .. Minimal(1, "b", "10.0.0.2"), .. Entry(2, ("Name", "c"))]);

		// Act and Assert
		await AssertRefusedAsync(configuration, TOO_MANY_ENTRIES, maxEntries: 2);
	}

	/// <summary>
	/// Verifies that a field that is longer than the limit is refused with the fixed text of the field limit: a name, a host, an attribute key and an attribute value.
	/// </summary>
	/// <param name="member">The key of the value below the entry.</param>
	/// <param name="isKey">Whether the long text is the last segment of the key (an attribute key) and not the value.</param>
	[Theory]
	[InlineData("Name", false)]
	[InlineData("Host", false)]
	[InlineData("DeviceType", false)]
	[InlineData("CredentialDomain", false)]
	[InlineData("DeviceKey", false)]
	[InlineData("Attributes:site", false)]
	[InlineData("Attributes:", true)]
	public async Task ListAsync_WithAFieldOverTheLimit_RefusesTheWholeInventory(string member, bool isKey)
	{
		// Arrange
		string seventeen = new('x', 17);
		(string Member, string? Value) over = isKey ? (member + seventeen, "v") : (member, seventeen);
		(string Member, string? Value)[] members = [.. (((string, string?)[])[("Name", "n"), ("Host", "h")]).Where(member => !string.Equals(member.Item1, over.Member, StringComparison.Ordinal)), over];
		IConfiguration configuration = Config([.. Minimal(0, "ok", "10.0.0.1"), .. Entry(1, members)]);

		// Act and Assert
		await AssertRefusedAsync(configuration, FIELD_TOO_LONG, maxFieldChars: 16, mustNotAppear: [seventeen]);
	}

	#endregion
}
