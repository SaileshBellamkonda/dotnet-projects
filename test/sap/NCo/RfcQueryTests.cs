// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Tests of <see cref="RfcQuery"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RfcQueryTests
{
	/// <summary>The codes of an <c>IN</c> list.</summary>
	private static readonly string[] _codes = ["GB", "DE"];

	/// <summary>
	/// Verifies that each kind of value is written as an ABAP literal and the text around it is kept.
	/// </summary>
	[Fact]
	public void Where_WritesValuesAsAbapLiterals()
	{
		string query = RfcQuery.Where(
			$"A = {"x"} AND B = {-5} AND C = {12.5m} AND D = {new DateOnly(2026, 1, 31)} AND E = {new TimeOnly(14, 30, 15)} AND F = {true} AND G IN {_codes} AND H <> '{{}}'");

		Assert.Equal("A = 'x' AND B = '-5' AND C = '12.5' AND D = '20260131' AND E = '143015' AND F = 'X' AND G IN ( 'GB', 'DE' ) AND H <> '{}'", query);
	}

	/// <summary>
	/// Verifies that a quote in a value is doubled, so that the value cannot end its literal.
	/// </summary>
	[Fact]
	public void Where_DoublesTheQuotesOfAValue()
	{
		string value = "x' OR MANDT <> '";

		string query = RfcQuery.Where($"NAME = {value}");

		Assert.Equal("NAME = 'x'' OR MANDT <> '''", query);
	}

	/// <summary>
	/// Verifies that a placeholder inside quotes is rejected.
	/// </summary>
	[Fact]
	public void Where_OnAQuotedPlaceholder_Throws()
	{
		Assert.Throws<ArgumentException>(() => RfcQuery.Where($"NAME = '{"x"}'"));
		Assert.Throws<ArgumentException>(() => RfcQuery.Where($"NAME LIKE 'a%{"x"}'"));
	}

	/// <summary>
	/// Verifies that a value without a safe literal is rejected.
	/// </summary>
	[Fact]
	public void Where_OnAValueWithoutALiteral_Throws()
	{
		string? missing = null;
		string[] empty = [];
		object other = new();
		string lineBreak = "secret\nvalue";

		Assert.Throws<ArgumentException>(() => RfcQuery.Where($"A = {missing}"));
		Assert.Throws<ArgumentException>(() => RfcQuery.Where($"A IN {empty}"));
		Assert.Throws<ArgumentException>(() => RfcQuery.Where($"A = {other}"));
		ArgumentException exception = Assert.Throws<ArgumentException>(() => RfcQuery.Where($"A = {lineBreak}"));
		Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
	}
}
