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
