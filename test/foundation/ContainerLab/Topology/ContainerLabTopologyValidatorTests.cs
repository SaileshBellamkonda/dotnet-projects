// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Topology;

/// <summary>
/// Unit tests for <see cref="ContainerLabTopologyValidator"/>: the Go-template-injection guard and the
/// <c>$</c>-escaping behavior, exercised across the field positions <see cref="ContainerLabTopologyDocumentWriter"/>
/// actually validates (node name, image, env value, label value, cmd).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class ContainerLabTopologyValidatorTests
{
	/// <summary>Verifies that a <see langword="null"/> value is rejected.</summary>
	[Fact]
	public void ValidateAndEscape_WithNullValue_Throws()
	{
		// Arrange & Act
		static void act() => ContainerLabTopologyValidator.ValidateAndEscape(null!, "image");

		// Assert
		Assert.Throws<ArgumentNullException>(act);
	}

	/// <summary>Verifies that a blank field name is rejected.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void ValidateAndEscape_WithNullOrWhiteSpaceFieldName_Throws(string? fieldName)
	{
		// Arrange & Act
		void act() => ContainerLabTopologyValidator.ValidateAndEscape("alpine:3.20", fieldName!);

		// Assert
		Assert.ThrowsAny<ArgumentException>(act);
	}

	/// <summary>Verifies that a value with no special characters passes through unchanged.</summary>
	[Fact]
	public void ValidateAndEscape_WithPlainValue_ReturnsUnchanged()
	{
		// Arrange & Act
		string result = ContainerLabTopologyValidator.ValidateAndEscape("alpine:3.20", "image");

		// Assert
		Assert.Equal("alpine:3.20", result);
	}

	/// <summary>
	/// Verifies that a literal '$' is escaped to "$$" at each field position the writer validates: node name,
	/// image, env value, label value, and cmd.
	/// </summary>
	[Theory]
	[InlineData("node name", "n$1")]
	[InlineData("image", "registry.example.com/img:$tag")]
	[InlineData("env value", "secret-is-$ecret-not-$2")]
	[InlineData("label value", "cost-center=$42")]
	[InlineData("cmd", "echo $HOME && echo $PATH")]
	public void ValidateAndEscape_WithDollarSign_EscapesEveryDollarToDoubleDollar(string fieldName, string original)
	{
		// Arrange & Act
		string escaped = ContainerLabTopologyValidator.ValidateAndEscape(original, fieldName);

		// Assert
		Assert.Equal(original.Count(c => c == '$') * 2, escaped.Count(c => c == '$'));
	}

	/// <summary>
	/// Verifies that escaping round-trips: replacing every "$$" back to "$" recovers the original value exactly, at
	/// each field position.
	/// </summary>
	[Theory]
	[InlineData("node name", "n$1")]
	[InlineData("image", "registry.example.com/img:$tag")]
	[InlineData("env value", "secret=$ecret")]
	[InlineData("label value", "note=costs-$5")]
	[InlineData("cmd", "echo $HOME")]
	public void ValidateAndEscape_RoundTrip_UnescapingDoubleDollarRecoversOriginal(string fieldName, string original)
	{
		// Arrange & Act
		string escaped = ContainerLabTopologyValidator.ValidateAndEscape(original, fieldName);
		string unescaped = escaped.Replace("$$", "$", StringComparison.Ordinal);

		// Assert
		Assert.Equal(original, unescaped);
	}

	/// <summary>
	/// Verifies that containerlab's own documented <c>${var}</c> variable-expansion syntax is escaped, not
	/// rejected: it is a separate, documented mechanism from the Go template engine's <c>{{ }}</c> delimiters.
	/// </summary>
	[Fact]
	public void ValidateAndEscape_WithDollarBraceExpansionSyntax_EscapesRatherThanThrows()
	{
		// Arrange & Act
		string escaped = ContainerLabTopologyValidator.ValidateAndEscape("${HOME}/data", "cmd");

		// Assert
		Assert.Equal("$${HOME}/data", escaped);
	}

	/// <summary>
	/// Verifies that a value containing a literal Go template open delimiter is rejected at each field position.
	/// </summary>
	[Theory]
	[InlineData("node name", "{{bad}}")]
	[InlineData("image", "alpine:{{.Tag}}")]
	[InlineData("env value", "{{.Secret}}")]
	[InlineData("label value", "team-{{.Name}}")]
	[InlineData("cmd", "echo {{.Value}}")]
	public void ValidateAndEscape_WithOpenTemplateDelimiter_Throws(string fieldName, string malicious)
	{
		// Arrange & Act
		void act() => ContainerLabTopologyValidator.ValidateAndEscape(malicious, fieldName);

		// Assert
		Assert.Throws<ContainerLabException>(act);
	}

	/// <summary>Verifies that a value containing only a literal Go template close delimiter is also rejected.</summary>
	[Fact]
	public void ValidateAndEscape_WithCloseTemplateDelimiterOnly_Throws()
	{
		// Arrange & Act
		static void act() => ContainerLabTopologyValidator.ValidateAndEscape("trailing}}junk", "cmd");

		// Assert
		Assert.Throws<ContainerLabException>(act);
	}

	/// <summary>Verifies that the exception message names the field but never echoes the rejected value (which may carry a secret).</summary>
	[Fact]
	public void ValidateAndEscape_WithTemplateInjection_MessageNamesFieldNotValue()
	{
		// Arrange & Act
		ContainerLabException exception = Assert.Throws<ContainerLabException>(
			() => ContainerLabTopologyValidator.ValidateAndEscape("{{.Secret}}", "env value"));

		// Assert
		Assert.Contains("env value", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(".Secret", exception.Message, StringComparison.Ordinal);
	}
}
