// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Vectors;

public sealed partial class FormatVersion2TypedVectorTests
{
	/// <summary>A typed cell exposes the captured text, the type, the canonical text and the value of the matching .NET type; an accessor of another type answers no.</summary>
	[Fact]
	public void Extract_TypedCells_ExposeTheTextTheTypeTheCanonicalTextAndTheValue()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 2

			field I  `\S+`  as int
			field U  `\S+`  as uint
			field B  `\S+`  as bool
			field D  `\S+`  as duration
			field Z  `\S+`  as bytes
			field A4 `\S+`  as ipv4
			field A6 `\S+`  as ipv6
			field M  `\S+`  as mac

			state Start
					match `{{I}}\s+{{U}}\s+{{B}}\s+{{D}}\s+{{Z}}\s+{{A4}}\s+{{A6}}\s+{{M}}\s*$` then emit
			""");

		// Act
		ExtractResult result = template.Extract("+007 018 Enabled 1w2d 10KiB 192.0.2.1 2001:DB8::1 AABB.CCDD.EEFF\n");

		// Assert
		ExtractRecord record = Assert.Single(result.Records);
		Assert.Empty(result.Diagnostics);
		Assert.Equal("+007", record["I"].Text);
		Assert.Equal(FieldType.Int, record["I"].Type);
		Assert.Equal("7", record["I"].Canonical);
		Assert.True(record["I"].TryGetInt64(out long signed));
		Assert.Equal(7L, signed);
		Assert.False(record["I"].TryGetUInt64(out _));
		Assert.True(record["U"].TryGetUInt64(out ulong unsigned));
		Assert.Equal(18UL, unsigned);
		Assert.Equal("true", record["B"].Canonical);
		Assert.True(record["B"].TryGetBoolean(out bool flag));
		Assert.True(flag);
		Assert.True(record["D"].TryGetTimeSpan(out TimeSpan span));
		Assert.Equal(new TimeSpan(9, 0, 0, 0), span);
		Assert.Equal("10240", record["Z"].Canonical);
		Assert.True(record["Z"].TryGetUInt64(out ulong bytes));
		Assert.Equal(10240UL, bytes);
		Assert.True(record["A4"].TryGetAddress(out System.Net.IPAddress? ipv4));
		Assert.Equal(System.Net.IPAddress.Parse("192.0.2.1"), ipv4);
		Assert.Equal("2001:db8::1", record["A6"].Canonical);
		Assert.True(record["A6"].TryGetAddress(out System.Net.IPAddress? ipv6));
		Assert.Equal(System.Net.IPAddress.Parse("2001:db8::1"), ipv6);
		Assert.Equal(FieldType.Mac, record["M"].Type);
		Assert.Equal("aa:bb:cc:dd:ee:ff", record["M"].Canonical);
		Assert.Equal("AABB.CCDD.EEFF", record["M"].Text);
		Assert.False(record["M"].TryGetAddress(out _));
		Assert.False(record["M"].TryGetInt64(out _));
		Assert.False(record["I"].TryGetBoolean(out _));
	}

	/// <summary>The default value and the values made by <c>FromText</c> and <c>FromItems</c> are text cells.</summary>
	[Fact]
	public void TypeName_DefaultFromTextAndFromItems_AreText()
	{
		// Arrange & Act
		FieldType[] types =
		[
			default(FieldValue).Type,
			FieldValue.FromText("12").Type,
			FieldValue.FromItems(["1"]).Type,
		];

		// Assert
		Assert.All(types, static type => Assert.Equal(FieldType.Text, type));
		Assert.Equal("12", FieldValue.FromText("12").Canonical);
		Assert.False(FieldValue.FromText("12").TryGetInt64(out _));
	}

	/// <summary>Equality of a cell and of a record compares texts: a typed cell equals a text cell with the same text and no other typed cell.</summary>
	[Fact]
	public void Equals_TypedCell_ComparesTheTextAndIgnoresTheType()
	{
		// Arrange
		TextExtractTemplate typed = Compile("textextract 2\n\nfield N `\\d+` as int\n\nstate Start\n\tmatch `{{N}}` then emit\n");
		TextExtractTemplate plain = Compile("textextract 2\n\nfield N `\\d+`\n\nstate Start\n\tmatch `{{N}}` then emit\n");

		// Act
		ExtractResult typedResult = typed.Extract("007\n");
		ExtractResult plainResult = plain.Extract("007\n");

		// Assert
		Assert.Equal(FieldValue.FromText("007"), typedResult.Records[0]["N"]);
		Assert.Equal(plainResult.Records[0]["N"], typedResult.Records[0]["N"]);
		Assert.Equal(plainResult.Records[0], typedResult.Records[0]);
		Assert.NotEqual(FieldValue.FromText("7"), typedResult.Records[0]["N"]);
	}
}
