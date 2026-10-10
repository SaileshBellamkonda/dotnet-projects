// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

/// <summary>
/// Tests for the normalization of parameter names in <see cref="NpgsqlConnectionExtensions"/>.
/// </summary>
public class ParameterNameNormalizationTests
{
	/// <summary>
	/// The Turkish culture lowercases "I" to a dotless "ı", which would turn the parameter <c>ID</c> into a name the SQL text does not use.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NormalizeParameterName_ShouldLowercaseWithoutCultureRules_WhenTheCurrentCultureIsTurkish()
	{
		CultureInfo original = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

			Assert.Equal("id", NpgsqlConnectionExtensions.NormalizeParameterName("ID"));
			Assert.Equal("@invoice_id", NpgsqlConnectionExtensions.NormalizeParameterName("@INVOICE_ID"));
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}
	}

	/// <summary>
	/// A name that is already lowercase is not changed.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NormalizeParameterName_ShouldKeepALowercaseName()
	{
		Assert.Equal("customer_id", NpgsqlConnectionExtensions.NormalizeParameterName("customer_id"));
	}
}
