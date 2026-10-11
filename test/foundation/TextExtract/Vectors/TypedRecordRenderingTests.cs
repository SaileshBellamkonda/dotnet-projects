// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Vectors;

/// <summary>
/// Tests of the form in which the vector tests write a record of the types of format version 3: a decimal as a JSON number written
/// from its canonical text, a prefix as a JSON string.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TypedRecordRenderingTests
{
	/// <summary>A decimal cell is a number without quotes, and a prefix cell stays a string.</summary>
	[Fact]
	public void Json_DecimalAndPrefixCells_WritesTheDecimalAsANumber()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"textextract 3\nfield D `\\S+` as decimal\nfield P `\\S+` as cidr4\nstate Start\n  match `{{D}} {{P}}$` then emit\n");

		// Act
		ExtractResult result = template.Extract("007.500 10.0.0.0/8\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["""{"D": 7.5, "P": "10.0.0.0/8"}"""], TypedRecordRendering.Render(result));
	}
}
