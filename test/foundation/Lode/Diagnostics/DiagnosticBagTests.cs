// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Diagnostics;

/// <summary>
/// Tests of <see cref="DiagnosticBag"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DiagnosticBagTests
{
	/// <summary>Diagnostics are sorted by line, column and code.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-009")]
	public void ToList_ShouldSortByPosition()
	{
		// Arrange
		DiagnosticBag bag = new(5, source: null);

		// Act
		bag.Add(DiagnosticFactory.Create(DiagnosticCodes.GBLD0601, 1, 9, 0, string.Empty, source: null, "U+200E"));
		bag.Add(DiagnosticFactory.Create(DiagnosticCodes.GBLD0601, 1, 4, 0, string.Empty, source: null, "U+200E"));

		// Assert
		Assert.Equal([("GBLD0601", 4), ("GBLD0601", 9)], [.. bag.ToList().Select(d => (d.Code, d.Column))]);
	}

	/// <summary>A last warning says that diagnostics were dropped.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-010")]
	public void Add_ShouldDropWarningsBeyondTheLimit()
	{
		// Arrange
		DiagnosticBag bag = new(2, source: null);

		// Act
		bag.Add(DiagnosticFactory.Create(DiagnosticCodes.GBLD0601, 1, 1, 0, string.Empty, source: null, "U+200E"));
		bag.Add(DiagnosticFactory.Create(DiagnosticCodes.GBLD0601, 1, 2, 0, string.Empty, source: null, "U+200E"));
		bag.Add(DiagnosticFactory.Create(DiagnosticCodes.GBLD0601, 1, 3, 0, string.Empty, source: null, "U+200E"));

		// Assert
		Assert.Equal([("GBLD0601", 1), ("GBLD0601", 2), ("GBLD0024", 0)], [.. bag.ToList().Select(d => (d.Code, d.Column))]);
	}

	/// <summary>The error is never the diagnostic that is dropped.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-011")]
	public void Add_ShouldLetAnErrorReplaceAKeptWarning()
	{
		// Arrange
		DiagnosticBag bag = new(1, source: null);

		// Act
		bag.Add(DiagnosticFactory.Create(DiagnosticCodes.GBLD0601, 1, 1, 0, string.Empty, source: null, "U+200E"));
		bag.Add(DiagnosticFactory.Create(DiagnosticCodes.GBLD0101, 1, 4, 0, string.Empty, source: null, "U+200E"));

		// Assert
		Assert.Equal([("GBLD0101", 4), ("GBLD0024", 0)], [.. bag.ToList().Select(d => (d.Code, d.Column))]);
	}
}
