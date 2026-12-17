// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class ContributedNamesTests
{
	/// <summary>
	/// Verifies that a step and an activity are registered under the service key and a slash when the domain has a key, and under the name alone when it has none or a blank one, as both engines do.
	/// </summary>
	/// <param name="serviceKey">The service key.</param>
	/// <param name="expected">The name the engine registers.</param>
	[Theory]
	[InlineData(null, "Acme/Echo")]
	[InlineData("", "Acme/Echo")]
	[InlineData("  ", "Acme/Echo")]
	[InlineData("lab", "lab/Acme/Echo")]
	[InlineData("prod-eu", "prod-eu/Acme/Echo")]
	public void FinalName_PutsTheServiceKeyInFrontOfTheName_WhenTheDomainHasOne(string? serviceKey, string expected)
	{
		// Act
		string name = ContributedNames.FinalName(serviceKey, "Acme/Echo");

		// Assert
		Assert.Equal(expected, name);
	}

	/// <summary>
	/// Verifies that the final name of a missing name is refused as a missing argument.
	/// </summary>
	[Fact]
	public void FinalName_WithAMissingName_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(static () => ContributedNames.FinalName("lab", null!));

		// Assert
		Assert.Equal("name", exception.ParamName);
	}

	/// <summary>
	/// Verifies the operation rule, accepted vectors: the name in lower case with each slash turned into a dot, which is the operation that the instruments and the spans of a step are named after.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <param name="expected">The operation.</param>
	[Theory]
	[InlineData("Sample/Echo", "sample.echo")]
	[InlineData("Acme/Group/Echo", "acme.group.echo")]
	[InlineData("Acme/Echo2", "acme.echo2")]
	[InlineData("sample/echo", "sample.echo")]
	public void OperationFor_WithAWellShapedName_IsTheNameInLowerCaseWithDots(string name, string expected)
	{
		// Act
		string operation = ContributedNames.OperationFor(name);

		// Assert
		Assert.Equal(expected, operation);
	}

	/// <summary>
	/// Verifies the operation rule, refused vectors: a name that is not well shaped has no operation, so that request data can never create an instrument; the refusal is fixed text that does not repeat the name.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("Sample")]
	[InlineData("Sample/")]
	[InlineData("Sample/Ec ho")]
	[InlineData("Sample/Ec.ho")]
	[InlineData("Sample/1Echo")]
	[InlineData("Sample/Echo\nforged")]
	[InlineData("")]
	public void OperationFor_WithAMalformedName_ThrowsArgumentException(string name)
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => ContributedNames.OperationFor(name));

		// Assert
		Assert.Equal("name", exception.ParamName);
		Assert.StartsWith(GENERIC_SHAPE, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("forged", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an operation of a name that is too long, or missing, is refused.
	/// </summary>
	[Fact]
	public void OperationFor_WithANameThatIsTooLongOrMissing_IsRefused()
	{
		// Arrange
		string tooLong = "Acme/" + new string('a', 124);

		// Act and Assert
		Assert.Equal("name", Assert.Throws<ArgumentException>(() => ContributedNames.OperationFor(tooLong)).ParamName);
		Assert.Equal("name", Assert.Throws<ArgumentNullException>(static () => ContributedNames.OperationFor(null!)).ParamName);
	}

	/// <summary>
	/// Verifies that the reserved rule and the operation rule are as strict on the longest name as on a short one: a name of 128 characters has an operation of 128 characters.
	/// </summary>
	[Fact]
	public void OperationFor_WithTheLongestName_KeepsItsLength()
	{
		// Arrange
		string name = "Acme/" + new string('a', 123);

		// Act
		string operation = ContributedNames.OperationFor(name);

		// Assert
		Assert.Equal(128, operation.Length);
		Assert.Equal("acme." + new string('a', 123), operation);
	}
}
