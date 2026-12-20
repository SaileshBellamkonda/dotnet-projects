// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Tests of the mapping of SAP fields to properties and of the conversion of their values.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PropertySetterTests
{
	/// <summary>The setters of <see cref="Row"/>.</summary>
	private static readonly Dictionary<string, Action<object?, object?>> _setters = RfcDestinationExtensions.BuildPropertySetterCache<Row>();

	/// <summary>
	/// Verifies that every attribute names its fields, and that a property without one is named by itself in upper case.
	/// </summary>
	[Fact]
	public void BuildPropertySetterCache_UsesAttributeNamesThenThePropertyName()
	{
		string[] expected = ["AEDAT", "AKTIV", "BETRG", "ERDAT", "ERZET", "LIST1", "LIST2", "MATNR", "MULTI1", "MULTI2", "NOTE"];

		Assert.Equal(expected, _setters.Keys.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies the conversion of the SAP date, time, flag and number formats.
	/// </summary>
	[Fact]
	public void Setters_ReadSapFormats()
	{
		// Arrange
		Row row = new();

		// Act
		_setters["ERDAT"](row, "20260131");
		_setters["ERZET"](row, "143015");
		_setters["AKTIV"](row, "X");
		_setters["BETRG"](row, "12.50-");
		_setters["MATNR"](row, "  M-1  ");

		// Assert
		Assert.Equal(new DateOnly(2026, 1, 31), row.Created);
		Assert.Equal(new TimeOnly(14, 30, 15), row.At);
		Assert.True(row.Active);
		Assert.Equal(-12.50m, row.Amount);
		Assert.Equal("M-1", row.Material);
	}

	/// <summary>
	/// Verifies that the initial date means no date and a blank flag means <see langword="false"/>.
	/// </summary>
	[Fact]
	public void Setters_ReadInitialValues()
	{
		// Arrange
		Row row = new() { Changed = new DateOnly(2000, 1, 1), Active = true };

		// Act
		_setters["AEDAT"](row, "00000000");
		_setters["AKTIV"](row, " ");

		// Assert
		Assert.Null(row.Changed);
		Assert.False(row.Active);
	}

	/// <summary>
	/// Verifies that a value that cannot be converted is an error that names the field and leaves the value out.
	/// </summary>
	/// <param name="field">The SAP field.</param>
	/// <param name="value">The value that does not fit the property.</param>
	[Theory]
	[InlineData("ERZET", "240000")]
	[InlineData("ERDAT", "20261341")]
	[InlineData("BETRG", "private")]
	[InlineData("AKTIV", "Q")]
	public void Setters_OnAnUnreadableValue_ThrowWithoutTheValue(string field, string value)
	{
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => _setters[field](new Row(), value));

		Assert.Contains($"'{field}'", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(value, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>A row with a property for every kind of mapping.</summary>
	private sealed class Row
	{
		[RefName("matnr")]
		public string? Material { get; set; }

		[RefName("ERDAT")]
		public DateOnly Created { get; set; }

		[RefName("AEDAT")]
		public DateOnly? Changed { get; set; }

		[RefName("ERZET")]
		public TimeOnly At { get; set; }

		[RefName("AKTIV")]
		public bool Active { get; set; }

		[RefName("BETRG")]
		public decimal Amount { get; set; }

		[RefNameList("LIST1", "LIST2")]
		public string? Listed { get; set; }

		[MultiRefName("MULTI1")]
		[MultiRefNameList("MULTI2")]
		public string? Multiple { get; set; }

		public string? Note { get; set; }
	}
}
