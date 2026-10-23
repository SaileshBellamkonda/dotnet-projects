// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests of <see cref="ConfigurationDeviceInventorySource"/>: that devices are bound from a configuration section, that an entry is judged by the same rules and the same fixed texts as an inventory file, that a member that
/// is not part of the format (a secret among them) refuses the whole inventory, the limits, cancellation and the options. The reload behaviour has its own file of tests.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ConfigurationDeviceInventorySourceTests
{
	// The fixed texts are written out here, not read from the source, so a changed text is a failing test.
	private const string WRONG_SHAPE = "The inventory file does not have the documented shape. Its members or columns and the types of its values are fixed.";

	private const string ENTRY_INVALID = "An inventory entry is not valid. It needs a name and a host; no identifying field may be blank, padded with white space or hold a control character; a port is from 1 to 65535; a device key has at most 512 characters.";

	private const string TOO_MANY_ENTRIES = "The inventory file has more entries than the limit.";

	private const string FIELD_TOO_LONG = "An inventory field is longer than the limit.";

	private const string DUPLICATE_NAME = "Two inventory entries have the same name. Names are compared ignoring case.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static IConfiguration Config(params IEnumerable<(string Key, string? Value)> values) =>
		new ConfigurationBuilder().AddInMemoryCollection(values.Select(static pair => new KeyValuePair<string, string?>(pair.Key, pair.Value))).Build();

	private static IEnumerable<(string Key, string? Value)> Entry(int index, params IEnumerable<(string Member, string? Value)> members) =>
		members.Select(member => ($"NetTiller:Inventory:{index}:{member.Member}", member.Value));

	private static IEnumerable<(string Key, string? Value)> Minimal(int index, string name, string host) => Entry(index, ("Name", name), ("Host", host));

	private static ConfigurationDeviceInventorySource NewSource(IConfiguration configuration, int maxEntries = DeviceInventoryConfigurationOptions.DEFAULT_MAX_ENTRIES, int maxFieldChars = DeviceInventoryConfigurationOptions.DEFAULT_MAX_FIELD_CHARS, string name = "configuration", string sectionPath = "NetTiller:Inventory") =>
		new(configuration, new DeviceInventoryConfigurationOptions { SectionPath = sectionPath, Name = name, MaxEntries = maxEntries, MaxFieldChars = maxFieldChars });

	private static async Task<List<DeviceInventoryEntry>> ReadAllAsync(ConfigurationDeviceInventorySource source, CancellationToken cancellationToken)
	{
		List<DeviceInventoryEntry> entries = [];
		await foreach (DeviceInventoryEntry entry in source.ListAsync(cancellationToken))
		{
			entries.Add(entry);
		}

		return entries;
	}

	/// <summary>Reads the section and asserts that it is refused with the fixed text, that nothing was yielded before the refusal, and that none of the given texts appears in the message.</summary>
	private static async Task AssertRefusedAsync(IConfiguration configuration, string expectedMessage, int maxEntries = DeviceInventoryConfigurationOptions.DEFAULT_MAX_ENTRIES, int maxFieldChars = DeviceInventoryConfigurationOptions.DEFAULT_MAX_FIELD_CHARS, params IEnumerable<string> mustNotAppear)
	{
		int yielded = 0;
		InvalidDataException failure = await Assert.ThrowsAsync<InvalidDataException>(async () =>
		{
			await foreach (DeviceInventoryEntry entry in NewSource(configuration, maxEntries, maxFieldChars).ListAsync(Ct))
			{
				yielded++;
				_ = entry;
			}
		});

		Assert.Equal(expectedMessage, failure.Message);
		Assert.Null(failure.InnerException);
		Assert.Equal(0, yielded);
		Assert.DoesNotContain("NetTiller:Inventory", failure.Message, StringComparison.Ordinal);
		foreach (string text in mustNotAppear)
		{
			Assert.DoesNotContain(text, failure.Message, StringComparison.Ordinal);
		}
	}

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

	#region Listing

	/// <summary>
	/// Verifies that a listing that is refused yields nothing, even when the invalid entry is the last of many: the section is read and checked whole before the first entry is returned.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithAnInvalidEntryAfterValidOnes_YieldsNothing()
	{
		// Arrange
		IConfiguration configuration = Config([.. Minimal(0, "a", "10.0.0.1"), .. Minimal(1, "b", "10.0.0.2"), .. Entry(2, ("Name", "c"))]);
		await using IAsyncEnumerator<DeviceInventoryEntry> enumerator = NewSource(configuration).ListAsync(Ct).GetAsyncEnumerator(Ct);

		// Act and Assert
		_ = await Assert.ThrowsAsync<InvalidDataException>(async () => await enumerator.MoveNextAsync());
	}

	/// <summary>
	/// Verifies that the listing does not start before the enumeration does: asking for it reads nothing and throws nothing, and the refusal comes from the enumeration.
	/// </summary>
	[Fact]
	public async Task ListAsync_BeforeTheEnumerationStarts_ReadsNothing()
	{
		// Arrange
		IConfiguration configuration = Config(Entry(0, ("Name", "c")));
		ConfigurationDeviceInventorySource source = NewSource(configuration);

		// Act
		IAsyncEnumerable<DeviceInventoryEntry> listing = source.ListAsync(Ct);

		// Assert
		await using IAsyncEnumerator<DeviceInventoryEntry> enumerator = listing.GetAsyncEnumerator(Ct);
		_ = await Assert.ThrowsAsync<InvalidDataException>(async () => await enumerator.MoveNextAsync());
	}

	/// <summary>
	/// Verifies that a cancelled token stops the listing before any entry is read.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithACancelledToken_ThrowsOperationCanceled()
	{
		// Arrange
		IConfiguration configuration = Config(Minimal(0, "a", "10.0.0.1"));
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReadAllAsync(NewSource(configuration), cancelled.Token));
	}

	/// <summary>
	/// Verifies that a cancelled token stops a listing even when there is nothing to list: the cancellation is observed before the section is looked at.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithACancelledTokenAndNoEntries_ThrowsOperationCanceled()
	{
		// Arrange
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReadAllAsync(NewSource(Config()), cancelled.Token));
	}

	/// <summary>
	/// Verifies that the reading of the entries observes cancellation between entries: a token that is cancelled while the first entry is read stops the listing before the second entry is read, so the refusal of that entry is not reached.
	/// </summary>
	[Fact]
	public async Task ListAsync_CancelledWhileReadingTheEntries_StopsBeforeTheNextEntry()
	{
		// Arrange
		using CancellationTokenSource cts = new();
		CancellingProvider provider = new([.. Minimal(0, "a", "10.0.0.1"), .. Entry(1, ("Name", "b"))], cts);
		IConfigurationRoot root = new ConfigurationBuilder().Add(provider).Build();

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReadAllAsync(NewSource(root), cts.Token));
	}

	/// <summary>
	/// Verifies that a token that is cancelled between two entries stops the listing at the next step, after the first entry was returned.
	/// </summary>
	[Fact]
	public async Task ListAsync_CancelledBetweenEntries_StopsAtTheNextStep()
	{
		// Arrange
		IConfiguration configuration = Config([.. Minimal(0, "a", "10.0.0.1"), .. Minimal(1, "b", "10.0.0.2")]);
		using CancellationTokenSource cts = new();
		List<string> seen = [];

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
		{
			await foreach (DeviceInventoryEntry entry in NewSource(configuration).ListAsync(cts.Token))
			{
				seen.Add(entry.Name);
				await cts.CancelAsync();
			}
		});

		// Assert
		Assert.Equal(["a"], seen);
	}

	#endregion

	#region Options

	/// <summary>
	/// Verifies the defaults of the options and the name of a source.
	/// </summary>
	[Fact]
	public void Constructor_WithDefaults_NamesTheSourceConfiguration_AndReadsTheDefaultSection()
	{
		// Act
		DeviceInventoryConfigurationOptions options = new();
		ConfigurationDeviceInventorySource source = new(Config(), options);
		ConfigurationDeviceInventorySource named = NewSource(Config(), name: "cmdb.fleet");

		// Assert
		Assert.Equal("NetTiller:Inventory", options.SectionPath);
		Assert.Equal("configuration", options.Name);
		Assert.Equal(10_000, options.MaxEntries);
		Assert.Equal(1024, options.MaxFieldChars);
		Assert.Equal("configuration", source.Name);
		Assert.Equal("cmdb.fleet", named.Name);
	}

	/// <summary>
	/// Verifies that a missing argument is refused.
	/// </summary>
	[Fact]
	public void Constructor_WithNullArguments_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => new ConfigurationDeviceInventorySource(null!, new DeviceInventoryConfigurationOptions()));
		_ = Assert.Throws<ArgumentNullException>(static () => new ConfigurationDeviceInventorySource(Config(), null!));
	}

	/// <summary>
	/// Verifies that a section path that is blank is refused, with a message that does not quote it.
	/// </summary>
	/// <param name="sectionPath">The path.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void Constructor_WithABlankSectionPath_Throws(string sectionPath)
	{
		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => NewSource(Config(), sectionPath: sectionPath));

		// Assert
		Assert.Equal("options", failure.ParamName);
	}

	/// <summary>
	/// Verifies that a name that is not a valid name of a source is refused with the fixed text.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("")]
	[InlineData("two words")]
	[InlineData("slash/name")]
	public void Constructor_WithAnInvalidName_Throws(string name)
	{
		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => NewSource(Config(), name: name));

		// Assert
		Assert.Equal("The name of an inventory source has 1 to 64 letters, digits, dots, hyphens or underscores. (Parameter 'options')", failure.Message);
		Assert.Equal("options", failure.ParamName);
	}

	/// <summary>
	/// Verifies the ranges of the limits: the ends are accepted and a value outside them is refused.
	/// </summary>
	[Fact]
	public void Constructor_WithLimitsAtAndBeyondTheirRanges_AcceptsTheEnds_AndRefusesBeyond()
	{
		// Act
		ConfigurationDeviceInventorySource lowest = NewSource(Config(), maxEntries: 1, maxFieldChars: 16);
		ConfigurationDeviceInventorySource highest = NewSource(Config(), maxEntries: 1_000_000, maxFieldChars: 65_536);
		ArgumentOutOfRangeException noEntries = Assert.Throws<ArgumentOutOfRangeException>(() => NewSource(Config(), maxEntries: 0));
		ArgumentOutOfRangeException tooManyEntries = Assert.Throws<ArgumentOutOfRangeException>(() => NewSource(Config(), maxEntries: 1_000_001));
		ArgumentOutOfRangeException tooShortFields = Assert.Throws<ArgumentOutOfRangeException>(() => NewSource(Config(), maxFieldChars: 15));
		ArgumentOutOfRangeException tooLongFields = Assert.Throws<ArgumentOutOfRangeException>(() => NewSource(Config(), maxFieldChars: 65_537));

		// Assert
		Assert.Equal("configuration", lowest.Name);
		Assert.Equal("configuration", highest.Name);
		Assert.Equal("options", noEntries.ParamName);
		Assert.Equal("options", tooManyEntries.ParamName);
		Assert.Equal("options", tooShortFields.ParamName);
		Assert.Equal("options", tooLongFields.ParamName);
	}

	#endregion

	// Records every key it is asked for, so that a test can say which values were read and which were not.
	private sealed class RecordingProvider(IEnumerable<(string Key, string? Value)> values) : ConfigurationProvider, IConfigurationSource
	{
		private readonly List<string> _requested = [];

		public IReadOnlyList<string> Requested => _requested;

		public override void Load() => Data = values.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.OrdinalIgnoreCase);

		public override bool TryGet(string key, out string? value)
		{
			_requested.Add(key);
			return base.TryGet(key, out value);
		}

		public IConfigurationProvider Build(IConfigurationBuilder builder) => this;
	}

	// Cancels the token when the name of the first entry is read, which happens while the source reads the entries.
	private sealed class CancellingProvider(IEnumerable<(string Key, string? Value)> values, CancellationTokenSource cancellation) : ConfigurationProvider, IConfigurationSource
	{
		public override void Load() => Data = values.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.OrdinalIgnoreCase);

		public override bool TryGet(string key, out string? value)
		{
			if (key == "NetTiller:Inventory:0:Name")
			{
				cancellation.Cancel();
			}

			return base.TryGet(key, out value);
		}

		public IConfigurationProvider Build(IConfigurationBuilder builder) => this;
	}
}
