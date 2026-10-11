// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// The lookup of the pinned numbers of a bundle folder in <see cref="BundleSanityTests"/>: a folder is found by the end of its path on whole folder names, two folders find their own rows, and a folder without a row fails loudly,
/// so a bundle folder cannot join the conformance suite without its numbers being pinned.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BundleLayoutLookupTests
{
	private static readonly BundleSanityTests.Layout _beta = new(10, 8, "v1\n", ["TX0001=1"], 1, 0, 0);

	private static readonly BundleSanityTests.Layout _vendor = new(3, 3, "v1\n", [], 0, 0, 0);

	private static readonly (string PathEnd, BundleSanityTests.Layout Layout)[] _rows =
	[
		("Drivers/Beta/templates", _beta),
		("Drivers/Acme/templates", _vendor),
	];

	/// <summary>Two folders, each with a row, find their own rows, with either kind of directory separator.</summary>
	[Fact]
	public void LayoutOf_TwoFoldersWithRows_FindsTheRowOfEach()
	{
		// Arrange & Act
		BundleSanityTests.Layout beta = BundleSanityTests.LayoutOf("/repo/src/nettiller/Drivers/Beta/templates", _rows);
		BundleSanityTests.Layout vendor = BundleSanityTests.LayoutOf("C:\\repo\\src\\nettiller\\Drivers\\Acme\\templates", _rows);

		// Assert
		Assert.Same(_beta, beta);
		Assert.Same(_vendor, vendor);
	}

	/// <summary>A folder with no row is refused, naming the folder, and a path that only ends in the same letters as a row, without a folder boundary, is no match.</summary>
	/// <param name="directory">The directory of the folder.</param>
	[Theory]
	[InlineData("/repo/src/nettiller/Drivers/Other/templates")]
	[InlineData("/repo/src/nettiller/Drivers/NotAcme/templates")]
	[InlineData("/repo/src/nettiller/NotDrivers/Beta/templates")]
	[InlineData("/repo/src/nettiller/Drivers/Acme/templates/extra")]
	public void LayoutOf_FolderWithoutARow_ThrowsAndNamesTheFolder(string directory)
	{
		// Arrange & Act
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => BundleSanityTests.LayoutOf(directory, _rows));

		// Assert
		Assert.Contains("'" + directory + "' has no row in the pinned layouts", error.Message, StringComparison.Ordinal);
	}

	/// <summary>Missing arguments are refused and named.</summary>
	[Fact]
	public void LayoutOf_WithoutADirectoryOrRows_ThrowsAndNamesTheArgument()
	{
		// Arrange & Act
		ArgumentNullException noDirectory = Assert.Throws<ArgumentNullException>(static () => BundleSanityTests.LayoutOf(null!, _rows));
		ArgumentNullException noRows = Assert.Throws<ArgumentNullException>(static () => BundleSanityTests.LayoutOf("/repo/a", null!));

		// Assert
		Assert.Equal("directory", noDirectory.ParamName);
		Assert.Equal("layouts", noRows.ParamName);
	}
}
