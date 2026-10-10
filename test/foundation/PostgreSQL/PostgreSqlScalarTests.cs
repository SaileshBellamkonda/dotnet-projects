// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

/// <summary>
/// Tests for <see cref="PostgreSqlScalar"/>, which converts the raw result of a scalar command.
/// </summary>
public class PostgreSqlScalarTests
{
	/// <summary>
	/// A SQL NULL arrives as <see cref="DBNull"/>, which is not castable to the requested type and must read as the default.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_ShouldReturnDefault_WhenTheValueIsDBNull()
	{
		Assert.Equal(0, PostgreSqlScalar.Convert<int>(DBNull.Value));
		Assert.Null(PostgreSqlScalar.Convert<string>(DBNull.Value));
		Assert.Equal(Guid.Empty, PostgreSqlScalar.Convert<Guid>(DBNull.Value));
	}

	/// <summary>
	/// An empty result set yields <see langword="null"/>, which reads as the default.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_ShouldReturnDefault_WhenTheValueIsNull()
	{
		Assert.Equal(0L, PostgreSqlScalar.Convert<long>(null));
		Assert.Null(PostgreSqlScalar.Convert<string>(null));
	}

	/// <summary>
	/// A value that is already of the requested type is returned as it is.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_ShouldReturnTheValueUnchanged_WhenItHasTheRequestedType()
	{
		Guid id = Guid.NewGuid();

		Assert.Equal(id, PostgreSqlScalar.Convert<Guid>(id));
		Assert.Equal("text", PostgreSqlScalar.Convert<string>("text"));
		Assert.True(PostgreSqlScalar.Convert<bool>(true));
	}

	/// <summary>
	/// A server numeric type that differs from the requested one, such as the <see cref="long"/> that <c>count(*)</c> returns, is converted.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_ShouldConvertTheNumericType_WhenTheServerTypeDiffers()
	{
		Assert.Equal(42, PostgreSqlScalar.Convert<int>(42L));
		Assert.Equal(7L, PostgreSqlScalar.Convert<long>(7));
		Assert.Equal(1.5d, PostgreSqlScalar.Convert<double>(1.5m));
		Assert.Equal(3.25m, PostgreSqlScalar.Convert<decimal>(3.25d));
	}

	/// <summary>
	/// A value that cannot be represented in the requested type is reported, not truncated.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_ShouldThrowOverflowException_WhenTheValueDoesNotFitTheRequestedType()
	{
		Assert.Throws<OverflowException>(() => PostgreSqlScalar.Convert<int>(long.MaxValue));
	}

	/// <summary>
	/// A nullable requested type is converted through its underlying type and reads a SQL NULL as <see langword="null"/>.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_ShouldUseTheUnderlyingType_WhenTheRequestedTypeIsNullable()
	{
		Assert.Equal(5, PostgreSqlScalar.Convert<int?>(5L));
		Assert.Null(PostgreSqlScalar.Convert<int?>(DBNull.Value));
	}

	/// <summary>
	/// A value with no conversion to the requested type is reported as an invalid cast.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_ShouldThrowInvalidCastException_WhenNoConversionExists()
	{
		Assert.Throws<InvalidCastException>(() => PostgreSqlScalar.Convert<Guid>("not a guid"));
	}
}
