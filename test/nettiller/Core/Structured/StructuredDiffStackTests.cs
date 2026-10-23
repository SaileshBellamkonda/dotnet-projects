// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// A test of its own for a value so deep that copying it with recursion would end the process: kept apart so that a regression stops one class and names it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructuredDiffStackTests
{
	private const int HUNDREDS_OF_THOUSANDS = 200_000;

	/// <summary>A subtree nested hundreds of thousands of levels deep that sits at a shallow position is refused with an exception, not with a stack overflow that no handler can catch.</summary>
	[Fact]
	public void Compare_WithAnAddedSubtreeHundredsOfThousandsDeep_ThrowsInsteadOfOverflowingTheStack()
	{
		// Arrange
		JsonArray deep = StructuredDiffDepthTests.Nest(HUNDREDS_OF_THOUSANDS);
		JsonObject oldDocument = [];
		JsonObject newDocument = new() { ["x"] = deep };

		// Act & Assert
		_ = Assert.Throws<InvalidOperationException>(() => StructuredDiff.Compare(oldDocument, newDocument));
		_ = Assert.Throws<InvalidOperationException>(() => StructuredDiff.Compare(newDocument, oldDocument));
		_ = Assert.Throws<InvalidOperationException>(() => StructuredDiff.Compare(null, deep));
	}
}
