// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Tests of the model of an expected record: lower-cased names listed in ordinal order, and values that keep their kind.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExpectedRecordTests
{
	/// <summary>The names are lower-cased and listed in ordinal order whatever the order they were given in.</summary>
	[Fact]
	public void Of_MixedCaseNames_AreLowerCasedAndSorted()
	{
		// Arrange & Act
		ExpectedRecord record = ExpectedRecord.Of(("Zeta", FieldValue.FromText("z")), ("ALPHA", FieldValue.FromText("a")), ("Mid", FieldValue.FromText("m")));

		// Assert
		Assert.Equal(["alpha", "mid", "zeta"], record.Keys);
		Assert.Equal(3, record.Count);
	}

	/// <summary>A value keeps its kind: a text stays a text and a list stays a list.</summary>
	[Fact]
	public void TryGetValue_TextAndList_KeepTheirKind()
	{
		// Arrange
		ExpectedRecord record = ExpectedRecord.Of(("name", FieldValue.FromText("x")), ("ips", FieldValue.FromItems(["1"])));

		// Act
		bool hasName = record.TryGetValue("name", out FieldValue name);
		bool hasIps = record.TryGetValue("ips", out FieldValue ips);

		// Assert
		Assert.True(hasName);
		Assert.False(name.IsList);
		Assert.Equal("x", name.Text);
		Assert.True(hasIps);
		Assert.True(ips.IsList);
		Assert.Equal(["1"], ips.Items);
	}

	/// <summary>A name that the record does not have is not found, and a name is looked up in lower case only.</summary>
	[Fact]
	public void TryGetValue_UnknownOrUpperCaseName_ReturnsFalse()
	{
		// Arrange
		ExpectedRecord record = ExpectedRecord.Of(("name", FieldValue.FromText("x")));

		// Act
		bool unknown = record.TryGetValue("other", out _);
		bool upper = record.TryGetValue("NAME", out _);

		// Assert
		Assert.False(unknown);
		Assert.False(upper);
	}

	/// <summary>Two names that are the same once lower-cased are refused, because the record could not tell them apart.</summary>
	[Fact]
	public void Create_NamesEqualAfterLowerCasing_ThrowsArgumentException()
	{
		// Arrange
		KeyValuePair<string, FieldValue>[] cells =
		[
			new("Name", FieldValue.FromText("a")),
			new("NAME", FieldValue.FromText("b")),
		];

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => ExpectedRecord.Create(cells));

		// Assert
		Assert.Equal("cells", exception.ParamName);
	}

	/// <summary>The lower-casing uses the invariant culture, so a Turkish culture does not turn <c>I</c> into a dotless <c>i</c>.</summary>
	[Fact]
	public void NormalizeName_UnderTurkishCulture_UsesTheInvariantCulture()
	{
		// Arrange
		CultureInfo original = CultureInfo.CurrentCulture;
		string normalized;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

			// Act
			normalized = ExpectedRecord.NormalizeName("INTERFACE");
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}

		// Assert
		Assert.Equal("interface", normalized);
	}

	/// <summary>Null arguments are refused with the name of the parameter.</summary>
	[Fact]
	public void Create_NullCells_ThrowsArgumentNullException()
	{
		// Arrange & Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => ExpectedRecord.Create(null!));

		// Assert
		Assert.Equal("cells", exception.ParamName);
	}
}
