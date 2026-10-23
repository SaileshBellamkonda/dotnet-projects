// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="TemplateVariant"/>: the format version is 1, 2 or 3 and nothing else.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateVariantTests
{
	/// <summary>
	/// Verifies that the three known format versions are kept as given, together with the format and the source.
	/// </summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void Constructor_WithAKnownFormatVersion_KeepsTheValues(int version)
	{
		// Arrange
		TestTemplateSource source = new("alpha.template");

		// Act
		TemplateVariant variant = new("alpha-format", version, source);

		// Assert
		Assert.Equal("alpha-format", variant.Format);
		Assert.Equal(version, variant.FormatVersion);
		Assert.Same(source, variant.Source);
	}

	/// <summary>
	/// Verifies that the format version has no setter of any kind, so that a copy made with <c>with</c> cannot carry a version that the constructor would have refused.
	/// </summary>
	[Fact]
	public void FormatVersion_HasNoSetter()
	{
		// Arrange & Act
		PropertyInfo property = Assert.IsAssignableFrom<PropertyInfo>(typeof(TemplateVariant).GetProperty(nameof(TemplateVariant.FormatVersion)));

		// Assert
		Assert.Null(property.SetMethod);
	}

	/// <summary>
	/// Verifies that a format version other than 1, 2 and 3 is refused with fixed text that does not repeat the value.
	/// </summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(4)]
	[InlineData(-1)]
	[InlineData(123456)]
	public void Constructor_WithAnotherFormatVersion_IsRefusedWithFixedText(int version)
	{
		// Arrange & Act
		ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(() => new TemplateVariant("alpha-format", version, new TestTemplateSource()));

		// Assert
		Assert.Equal("FormatVersion", failure.ParamName);
		Assert.Equal("The format version of a template variant must be 1, 2 or 3. (Parameter 'FormatVersion')", failure.Message);
	}
}
