// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests that the configuration source and the file source draw the same lines. Both sources keep their own copy of the ranges of their limits, so the same literal values are fed to both through their public API: the ranges of the
/// options, and the boundaries of an inventory (the number of entries, the length of a field, a port) with the fixed text that each refusal has.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigurationInventoryParityTests : IDisposable
{
	private const string TOO_MANY_ENTRIES = "The inventory file has more entries than the limit.";

	private const string FIELD_TOO_LONG = "An inventory field is longer than the limit.";

	private const string ENTRY_INVALID = "An inventory entry is not valid. It needs a name and a host; no identifying field may be blank, padded with white space or hold a control character; a port is from 1 to 65535; a device key has at most 512 characters.";

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false);

	private readonly TempDirectory _temp = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private string Root => _temp.Combine("inventory");

	/// <inheritdoc/>
	public void Dispose() => _temp.Dispose();

	// What a listing came to, as one text: the number of entries it listed, or the fixed text of its refusal.
	private static async Task<string> OutcomeAsync(IDeviceInventorySource source, CancellationToken cancellationToken)
	{
		int count = 0;
		try
		{
			await foreach (DeviceInventoryEntry entry in source.ListAsync(cancellationToken))
			{
				_ = entry;
				count++;
			}
		}
		catch (InvalidDataException failure)
		{
			return failure.Message;
		}

		return $"listed:{count}";
	}

	// What the creation of a source came to, as one text.
	private static string Outcome(Exception? failure) => failure is null ? "accepted" : failure.GetType().Name;

	// The name of an entry: a letter for the index, then filler up to the length, so that the names of the entries of one inventory differ.
	private static string NameOf(int index, int nameLength) => (char)('a' + index) + new string('n', nameLength - 1);

	private FileDeviceInventorySource NewFileSource(string content, int maxEntries, int maxFieldChars)
	{
		_ = _temp.WriteFile(Path.Combine("inventory", "a.json"), _utf8.GetBytes(content));
		return new FileDeviceInventorySource(new DeviceInventoryFileOptions { Root = Root, Path = "a.json", MaxEntries = maxEntries, MaxFieldChars = maxFieldChars });
	}

	private static ConfigurationDeviceInventorySource NewConfigurationSource(IConfiguration configuration, int maxEntries, int maxFieldChars) =>
		new(configuration, new DeviceInventoryConfigurationOptions { MaxEntries = maxEntries, MaxFieldChars = maxFieldChars });

	/// <summary>
	/// Verifies that both sources accept and refuse the same limits: the ends of each range are accepted and the values just outside them are refused, whichever source is asked.
	/// </summary>
	/// <param name="maxEntries">The most entries.</param>
	/// <param name="maxFieldChars">The most characters of a field.</param>
	/// <param name="expected">What the creation of each source comes to: <c>accepted</c>, or the name of the exception type that refuses the limits.</param>
	[Theory]
	[InlineData(0, 1024, "ArgumentOutOfRangeException")]
	[InlineData(1, 1024, "accepted")]
	[InlineData(1_000_000, 1024, "accepted")]
	[InlineData(1_000_001, 1024, "ArgumentOutOfRangeException")]
	[InlineData(10_000, 15, "ArgumentOutOfRangeException")]
	[InlineData(10_000, 16, "accepted")]
	[InlineData(10_000, 65_536, "accepted")]
	[InlineData(10_000, 65_537, "ArgumentOutOfRangeException")]
	public void Constructor_AcceptsAndRefusesTheSameLimitsAsTheFileSource(int maxEntries, int maxFieldChars, string expected)
	{
		// Act
		Exception? fromConfiguration = Record.Exception(() => NewConfigurationSource(new ConfigurationBuilder().Build(), maxEntries, maxFieldChars));
		Exception? fromFile = Record.Exception(() => new FileDeviceInventorySource(new DeviceInventoryFileOptions { Root = Root, Path = "a.json", MaxEntries = maxEntries, MaxFieldChars = maxFieldChars }));

		// Assert
		Assert.Equal([expected, expected], [Outcome(fromFile), Outcome(fromConfiguration)]);
	}

	/// <summary>
	/// Verifies that both sources list the same inventory, or refuse it with the same fixed text, at the boundaries: as many entries as the limit and one more, a name of exactly the longest length and one character more, and the lowest
	/// and highest port with the values just outside them. The inventory is the same, written once as a JSON file and once as a configuration section.
	/// </summary>
	/// <param name="entryCount">The number of entries.</param>
	/// <param name="nameLength">The length of the name of each entry.</param>
	/// <param name="port">The port of each entry, or nothing.</param>
	/// <param name="maxEntries">The most entries.</param>
	/// <param name="maxFieldChars">The most characters of a field.</param>
	/// <param name="expected">What each listing comes to: <c>listed:</c> and the number of entries, or the fixed text of the refusal.</param>
	[Theory]
	[InlineData(2, 4, null, 2, 1024, "listed:2")]
	[InlineData(3, 4, null, 2, 1024, TOO_MANY_ENTRIES)]
	[InlineData(1, 16, null, 10_000, 16, "listed:1")]
	[InlineData(1, 17, null, 10_000, 16, FIELD_TOO_LONG)]
	[InlineData(1, 4, 1, 10_000, 1024, "listed:1")]
	[InlineData(1, 4, 65535, 10_000, 1024, "listed:1")]
	[InlineData(1, 4, 0, 10_000, 1024, ENTRY_INVALID)]
	[InlineData(1, 4, 65536, 10_000, 1024, ENTRY_INVALID)]
	public async Task ListAsync_ListsOrRefusesTheSameInventoryAsTheFileSource(int entryCount, int nameLength, int? port, int maxEntries, int maxFieldChars, string expected)
	{
		// Arrange
		string portText = port is { } number ? $"\"port\":{number}," : string.Empty;
		string json = "[" + string.Join(",", Enumerable.Range(0, entryCount).Select(index => $"{{{portText}\"name\":\"{NameOf(index, nameLength)}\",\"host\":\"h\"}}")) + "]";
		IEnumerable<(string Key, string? Value)> pairs = Enumerable.Range(0, entryCount).SelectMany(index => new (string Key, string? Value)[]
		{
			($"NetTiller:Inventory:{index}:Name", NameOf(index, nameLength)),
			($"NetTiller:Inventory:{index}:Host", "h"),
			($"NetTiller:Inventory:{index}:Port", port?.ToString(CultureInfo.InvariantCulture)),
		});
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(pairs.Select(static pair => new KeyValuePair<string, string?>(pair.Key, pair.Value))).Build();
		FileDeviceInventorySource fromFile = NewFileSource(json, maxEntries, maxFieldChars);
		ConfigurationDeviceInventorySource fromConfiguration = NewConfigurationSource(configuration, maxEntries, maxFieldChars);

		// Act
		string fromFileOutcome = await OutcomeAsync(fromFile, Ct);
		string fromConfigurationOutcome = await OutcomeAsync(fromConfiguration, Ct);

		// Assert
		Assert.Equal([expected, expected], [fromFileOutcome, fromConfigurationOutcome]);
	}
}
