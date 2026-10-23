// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests of the query for the free space of the local volume, whose answer the download turns into a refusal only when it knows the number: a volume it cannot ask is no reason to refuse.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileTransferEnvironmentFreeSpaceTests
{
	/// <summary>
	/// Verifies that the query reports the free bytes of the volume of an existing directory.
	/// </summary>
	[Fact]
	public void LocalFreeSpace_OfAnExistingDirectory_ReportsTheFreeBytes()
	{
		// Arrange
		using TempDirectory directory = new();

		// Act
		long? free = new FileTransferEnvironment().LocalFreeSpace(directory.Path);

		// Assert
		Assert.True(free > 0);
	}

	/// <summary>
	/// Verifies that a directory name the platform refuses (an empty one) is answered with no number instead of an exception.
	/// </summary>
	[Fact]
	public void LocalFreeSpace_WithAnEmptyDirectoryName_ReportsNoNumber()
	{
		// Arrange
		FileTransferEnvironment environment = new();

		// Act
		long? free = environment.LocalFreeSpace(string.Empty);

		// Assert
		Assert.Null(free);
	}

	/// <summary>
	/// Verifies that a missing directory name has no volume to ask, and is answered with no number.
	/// </summary>
	[Fact]
	public void LocalFreeSpace_WithNoDirectoryName_ReportsNoNumber()
	{
		// Arrange
		FileTransferEnvironment environment = new();

		// Act
		long? free = environment.LocalFreeSpace(null!);

		// Assert
		Assert.Null(free);
	}
}
