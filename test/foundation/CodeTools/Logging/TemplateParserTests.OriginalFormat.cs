// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

public sealed partial class TemplateParserTests
{
	#region ToOriginalFormat

	/// <summary>
	/// With an identity map, a well-formed template is written back unchanged.
	/// </summary>
	[Theory]
	[InlineData("Plain text")]
	[InlineData("Hello {Name}.")]
	[InlineData("{@Order,-5:N0} and {$Text} and {Plain}")]
	[InlineData("{{escaped}} and {Value:HH:mm}")]
	[InlineData("{A}{B}")]
	public void ToOriginalFormat_WithIdentityMap_RoundTrips(string text)
	{
		// Arrange
		MessageTemplate template = Parse(text);

		// Act
		string rendered = template.ToOriginalFormat(name => name);

		// Assert
		Assert.Equal(text, rendered);
	}

	/// <summary>
	/// Placeholder names are rewritten through the supplied map.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_RewritesNamesThroughTheMap()
	{
		// Arrange
		MessageTemplate template = Parse("Gerät {devicetype} auf {HOST}");
		Dictionary<string, string> spellings = new(StringComparer.Ordinal)
		{
			["devicetype"] = "DeviceType",
			["HOST"] = "Host",
		};

		// Act
		string rendered = template.ToOriginalFormat(name => spellings[name]);

		// Assert
		Assert.Equal("Gerät {DeviceType} auf {Host}", rendered);
	}

	/// <summary>
	/// The prefix, alignment and format survive the rewrite of the name.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_KeepsPrefixAlignmentAndFormat()
	{
		// Arrange
		MessageTemplate template = Parse("{@devicetype,-8:HH:mm}");

		// Act
		string rendered = template.ToOriginalFormat(name => name.ToUpperInvariant());

		// Assert
		Assert.Equal("{@DEVICETYPE,-8:HH:mm}", rendered);
	}

	/// <summary>
	/// The map receives the name without its prefix.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_PassesTheNameWithoutThePrefixToTheMap()
	{
		// Arrange
		MessageTemplate template = Parse("{@Order} {$Text} {Plain}");
		List<string> expected = ["Order", "Text", "Plain"];
		List<string> seen = [];

		// Act
		_ = template.ToOriginalFormat(name =>
		{
			seen.Add(name);

			return name;
		});

		// Assert
		Assert.Equal(expected, seen);
	}

	/// <summary>
	/// Braces in the literal text are escaped again.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_ReEscapesBracesInLiterals()
	{
		// Arrange
		MessageTemplate template = Parse("a {{ b }} {X} {{c}}");

		// Act
		string rendered = template.ToOriginalFormat(name => name);

		// Assert
		Assert.Equal("a {{ b }} {X} {{c}}", rendered);
	}

	/// <summary>
	/// An empty format is not written back.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_DropsAnEmptyFormat()
	{
		// Arrange
		MessageTemplate template = Parse("{A:} {B,3:}");

		// Act
		string rendered = template.ToOriginalFormat(name => name);

		// Assert
		Assert.Equal("{A} {B,3}", rendered);
	}

	/// <summary>
	/// A positive alignment written with a sign is written back without it.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_NormalizesTheAlignment()
	{
		// Arrange
		MessageTemplate template = Parse("{A, +7 }");

		// Act
		string rendered = template.ToOriginalFormat(name => name);

		// Assert
		Assert.Equal("{A,7}", rendered);
	}

	/// <summary>
	/// An empty template renders as an empty string.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_OfAnEmptyTemplate_IsEmpty()
	{
		// Arrange
		MessageTemplate template = Parse(string.Empty);

		// Act
		string rendered = template.ToOriginalFormat(name => name);

		// Assert
		Assert.Equal(string.Empty, rendered);
	}

	#endregion

	#region Equality

	/// <summary>
	/// Two parses of the same text are equal by value, which is what lets the incremental pipeline cache them.
	/// </summary>
	[Fact]
	public void TryParse_SameText_ProducesEqualTemplates()
	{
		// Arrange & Act
		MessageTemplate first = Parse("Hello {Name,5:N0} {{x}}");
		MessageTemplate second = Parse("Hello {Name,5:N0} {{x}}");

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>
	/// Different text produces different templates.
	/// </summary>
	[Fact]
	public void TryParse_DifferentFormat_ProducesDifferentTemplates()
	{
		// Arrange & Act
		MessageTemplate first = Parse("{A:N0}");
		MessageTemplate second = Parse("{A:N2}");

		// Assert
		Assert.NotEqual(first, second);
	}

	#endregion
}
