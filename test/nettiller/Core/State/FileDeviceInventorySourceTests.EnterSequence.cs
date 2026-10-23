// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// The tests of <see cref="FileDeviceInventorySource"/> for the Enter sequence of an entry: the JSON member and the CSV column.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FileDeviceInventorySourceTests
{
	/// <summary>
	/// Verifies that a JSON file can give the sequence as a name or as the escaped characters, and that both reach the target as the same characters.
	/// </summary>
	[Fact]
	public async Task ListAsync_Json_ReadsTheEnterSequenceAsANameOrAsCharacters()
	{
		// Arrange
		_ = Write("fleet.json", """[{"name":"a","host":"h","enterSequence":"CR"},{"name":"b","host":"h","EnterSequence":"\r"}]""");

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource("fleet.json"), Ct);

		// Assert
		Assert.Equal(["CR", "\r"], entries.Select(static entry => entry.EnterSequence));
		Assert.All(entries, static entry => Assert.Equal("\r", entry.ToTarget().EnterSequence));
	}

	/// <summary>
	/// Verifies that a CSV file can give the sequence as a name in a column.
	/// </summary>
	[Fact]
	public async Task ListAsync_Csv_ReadsTheEnterSequenceColumn()
	{
		// Arrange
		_ = Write("fleet.csv", "name,host,EnterSequence\na,h,CRLF\nb,h,\n");

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource("fleet.csv"), Ct);

		// Assert
		Assert.Equal("CRLF", entries[0].EnterSequence);
		Assert.Equal("\r\n", entries[0].ToTarget().EnterSequence);
		Assert.True(string.IsNullOrEmpty(entries[1].EnterSequence));
	}
}
