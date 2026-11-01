// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of <see cref="ScriptTempDirectory"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptTempDirectoryTests
{
	/// <summary>
	/// Verifies that a symbolic link above the last segment is resolved too: a temporary folder below a linked folder (as on macOS) must compare equal to what the shell prints.
	/// </summary>
	[Fact]
	public void RealPath_WithALinkAboveTheLastSegment_ResolvesIt()
	{
		// Arrange
		using ScriptTempDirectory directory = new();
		_ = Directory.CreateDirectory(directory.Combine("real", "inner"));
		ScriptTempDirectory.CreateLinkOrSkip(directory.Combine("alias"), directory.Combine("real"), directory: true);

		// Act
		string path = ScriptTempDirectory.RealPath(directory.Combine("alias", "inner"));

		// Assert
		Assert.Equal(directory.Combine("real", "inner"), path);
	}
}
