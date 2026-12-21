// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

public sealed partial class ConfigHashMatrixTests
{
	#region Rows

	/// <summary>
	/// Verifies that the explicit list has exactly 41 device types, so that a name that leaves the list fails here instead of being skipped.
	/// </summary>
	[Fact]
	public void PinnedDeviceTypes_AreFortyOne()
	{
		// Arrange & Act
		int count = _pinnedDeviceTypes.Length;

		// Assert
		Assert.Equal(41, count);
	}

	/// <summary>
	/// Verifies that the explicit list holds exactly the device types that have a pinned row, so that a device type that has a row and is not in the list, or the other way round, fails here.
	/// </summary>
	[Fact]
	public void PinnedDeviceTypes_AreTheKeysOfThePinnedRows()
	{
		// Arrange
		string[] listed = [.. _pinnedDeviceTypes.Order(StringComparer.Ordinal)];

		// Act
		string[] pinned = [.. ConfigHashMatrixData.Rows.Keys.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(listed, pinned);
	}

	/// <summary>
	/// Verifies that the rows of the listed device types hold 533 hashes in all, so that the matrix cannot cover fewer hashes than it pins.
	/// </summary>
	[Fact]
	public void PinnedRows_OfTheListedDeviceTypes_HoldFiveHundredThirtyThreeHashes()
	{
		// Arrange & Act
		int total = _pinnedDeviceTypes.Sum(static deviceType => ConfigHashMatrixData.Rows[deviceType].Length);

		// Assert
		Assert.Equal(533, total);
	}

	/// <summary>
	/// Verifies that every pinned row holds one hash for each of the 13 texts of the corpus, so that a row that grows or shrinks fails here.
	/// </summary>
	[Fact]
	public void PinnedRows_HoldOneHashForEveryTextOfTheCorpus()
	{
		// Arrange & Act
		int[] lengths = [.. ConfigHashMatrixData.Rows.Values.Select(static row => row.Length)];

		// Assert
		Assert.All(lengths, static length => Assert.Equal(13, length));
	}

	/// <summary>
	/// Verifies that the corpus holds exactly 13 texts, so that a text that leaves the corpus fails here: the rows pin 13 hashes each, and a corpus of 12 would check 492 of the 533.
	/// </summary>
	[Fact]
	public void Corpus_HoldsThirteenTexts()
	{
		// Arrange & Act
		int count = ConfigHashMatrixCorpus.Samples.Count;

		// Assert
		Assert.Equal(13, count);
	}

	/// <summary>
	/// Verifies that the two lists of device types (the built-in families and the family that applies every pattern) split the 41 device types of the matrix, and that the pinned rows say the same: the row of a device type of every
	/// family is the row of the device type null, and the row of a device type of a built-in family is not, so that a name that moves between the lists fails here.
	/// </summary>
	[Fact]
	public void EveryFamilyDeviceTypes_AreExactlyTheOnesWhoseRowIsTheRowOfNull()
	{
		// Arrange
		string[] nullRow = ConfigHashMatrixData.Rows[ConfigHashMatrixCorpus.NULL_DEVICE_TYPE];
		string[] listed = [.. _everyFamilyDeviceTypes.Concat(_builtInFamilyDeviceTypes).Order(StringComparer.Ordinal)];

		// Act
		string[] sameAsNull = [.. _pinnedDeviceTypes.Where(deviceType => ConfigHashMatrixData.Rows[deviceType].SequenceEqual(nullRow, StringComparer.Ordinal)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(41, listed.Length);
		Assert.Equal([.. _pinnedDeviceTypes.Order(StringComparer.Ordinal)], listed);
		Assert.Equal([.. _everyFamilyDeviceTypes.Order(StringComparer.Ordinal)], sameAsNull);
	}

	/// <summary>
	/// Verifies that the device types of the registry of the default drivers are the 25 fixed names, so that a driver that appears in the registry, or one that disappears from it, fails here.
	/// </summary>
	[Fact]
	public void RegistryDeviceTypes_OfTheDefaultDrivers_AreThePinnedNames()
	{
		// Arrange & Act
		string[] registered = [.. AllDrivers.Registry.DeviceTypes.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(_registryDeviceTypes, registered);
	}

	/// <summary>
	/// Verifies that every device type of the registry of the default drivers is in the explicit list, so that a driver of the registry always has a row.
	/// </summary>
	[Fact]
	public void RegistryDeviceTypes_OfTheDefaultDrivers_AreAllInTheExplicitList()
	{
		// Arrange & Act
		string[] withoutRow = [.. _registryDeviceTypes.Except(_pinnedDeviceTypes, StringComparer.Ordinal)];

		// Assert
		Assert.Empty(withoutRow);
	}

	#endregion
}
