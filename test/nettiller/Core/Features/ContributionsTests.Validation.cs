// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class ContributionsTests
{
	/// <summary>
	/// Verifies that a missing argument is refused as a missing argument, and names it.
	/// </summary>
	/// <param name="parameter">The name of the parameter that is missing.</param>
	[Theory]
	[InlineData("services")]
	[InlineData("scope")]
	[InlineData("pack")]
	[InlineData("owner")]
	[InlineData("contract")]
	[InlineData("names")]
	[InlineData("register")]
	public void TryRegister_WithAMissingArgument_ThrowsArgumentNullException(string parameter)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => Contributions.TryRegister(
			parameter == "services" ? null! : services,
			parameter == "scope" ? null! : new object(),
			ContributionKind.Step,
			parameter == "pack" ? null! : PACK,
			parameter == "owner" ? null! : OWNER_A,
			credentialDomain: null,
			parameter == "contract" ? null! : typeof(IAlphaSteps),
			parameter == "names" ? null! : [(ECHO, V1)],
			parameter == "register" ? null! : _noOp));

		// Assert
		Assert.Equal(parameter, exception.ParamName);
	}

	/// <summary>
	/// Verifies that a kind that is not a member of the enumeration is refused, and that the refusal records nothing.
	/// </summary>
	[Fact]
	public void TryRegister_WithAKindThatIsNotAMember_ThrowsArgumentOutOfRangeException_AndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => Register(services, scope, (ContributionKind)42, PACK, OWNER_A, null, typeof(IAlphaSteps), [(ECHO, V1)]));
		bool afterwards = Acme(services, scope);

		// Assert
		Assert.Equal("kind", exception.ParamName);
		Assert.True(afterwards);
	}

	/// <summary>
	/// Verifies the owner rule, accepted vectors: the full name of an assembly, and a name of the longest length that the name grammar allows.
	/// </summary>
	/// <param name="owner">The owner.</param>
	[Theory]
	[InlineData("GoldBull.NetTiller.Acme.Tests")]
	[InlineData("a")]
	[InlineData("Contoso.NetTiller.Management.State.Workflow.Steps")]
	[InlineData("0123456789012345678901234567890123456789012345678901234567890123")]
	public void TryRegister_WithAnOwnerOfTheNameGrammar_Registers(string owner)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		bool registered = Step(services, new object(), PACK, owner, typeof(IAlphaSteps), [(ECHO, V1)]);

		// Assert
		Assert.True(registered);
	}

	/// <summary>
	/// Verifies the owner rule, refused vectors: an owner that is blank, has a space or a slash, or is longer than the name grammar allows is refused with the fixed text of the feature model, without the owner in it; the refusal records
	/// nothing, so the same call with a good owner registers.
	/// </summary>
	/// <param name="owner">The owner.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("bad owner forged")]
	[InlineData("Contoso/Alpha")]
	[InlineData("01234567890123456789012345678901234567890123456789012345678901234")]
	public void TryRegister_WithAnOwnerOutsideTheNameGrammar_ThrowsArgumentException_AndRecordsNothing(string owner)
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		int calls = 0;

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Step(services, scope, PACK, owner, typeof(IAlphaSteps), [(ECHO, V1)], register: () => calls++));
		bool afterwards = Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => calls++);

		// Assert
		Assert.Equal("owner", exception.ParamName);
		Assert.StartsWith("The owner of a feature must be 1 to 64 letters, digits, dots, hyphens or underscores.", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("forged", exception.Message, StringComparison.Ordinal);
		Assert.True(afterwards);
		Assert.Equal(1, calls);
	}

	/// <summary>
	/// Verifies the pack rule, refused vectors: a pack that is not letters and digits that start with a letter, and a pack that first-party work reserves, are refused with the text of the policy, before the engine is called.
	/// </summary>
	/// <param name="pack">The pack.</param>
	/// <param name="expected">The start of the message.</param>
	[Theory]
	[InlineData("Acme.Tests", "The pack must be letters and digits that start with a letter, at most 126 characters.")]
	[InlineData("1Acme", "The pack must be letters and digits that start with a letter, at most 126 characters.")]
	[InlineData("", "The pack must be letters and digits that start with a letter, at most 126 characters.")]
	[InlineData("NetTiller", "The pack 'NetTiller' is a name that first-party steps, activities and workflows reserve. Choose the pack name of the package.")]
	[InlineData("itsm", "The pack 'itsm' is a name that first-party steps, activities and workflows reserve. Choose the pack name of the package.")]
	public void TryRegister_WithAPackThatBreaksThePolicy_ThrowsArgumentException_BeforeTheEngineIsCalled(string pack, string expected)
	{
		// Arrange
		ServiceCollection services = new();
		int calls = 0;

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Step(services, new object(), pack, OWNER_A, typeof(IAlphaSteps), [(pack + "/Echo", V1)], register: () => calls++));

		// Assert
		Assert.Equal("pack", exception.ParamName);
		Assert.StartsWith(expected, exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, calls);
	}

	/// <summary>
	/// Verifies the credential domain rule, accepted vectors: no key, and a key without a slash that is not reserved, for the step, which is registered under the key.
	/// </summary>
	/// <param name="domain">The key of the domain.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	[InlineData("prod-eu")]
	[InlineData("Nettillers")]
	public void TryRegister_WithAKeyWithoutASlash_Registers(string? domain)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		bool registered = Acme(services, new object(), domain);

		// Assert
		Assert.True(registered);
	}

	/// <summary>
	/// Verifies the credential domain rule, refused vectors: a key with a slash (a key a/b and a name b/c become the final name a/b/c, as the key a and the name b/b/c do), a blank key, and a reserved word in any case (the key NetTiller and the
	/// name Command/Send would give the final name of a first-party step) are refused with the one fixed text, before the engine is called, and the refusal records nothing.
	/// </summary>
	/// <param name="domain">The key of the domain.</param>
	[Theory]
	[InlineData("a/b")]
	[InlineData("/")]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("NetTiller")]
	[InlineData("nettiller")]
	[InlineData("ITSM")]
	[InlineData("dtfx")]
	public void TryRegister_WithAKeyThatBreaksThePolicy_ThrowsArgumentException_AndRecordsNothing(string domain)
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		int calls = 0;

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], domain, () => calls++));
		bool afterwards = Acme(services, scope);

		// Assert
		Assert.Equal("credentialDomain", exception.ParamName);
		Assert.StartsWith(DOMAIN_KEY, exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, calls);
		Assert.True(afterwards);
	}

	/// <summary>
	/// Verifies that the key of the domain is checked for a workflow too, though a workflow is registered without it: the rule is a rule of the registration and not of the name.
	/// </summary>
	[Fact]
	public void TryRegister_OfAWorkflow_WithAKeyThatBreaksThePolicy_ThrowsArgumentException()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Register(services, new object(), ContributionKind.Workflow, PACK, OWNER_A, "a/b", typeof(IAlphaSteps), [("Acme/Flow", V1)]));

		// Assert
		Assert.Equal("credentialDomain", exception.ParamName);
	}

	/// <summary>
	/// Verifies that a registration of no names is refused, and that an entry without a name or a version is refused.
	/// </summary>
	[Fact]
	public void TryRegister_WithNoNamesOrAnEmptyEntry_ThrowsArgumentException()
	{
		// Arrange
		ServiceCollection services = new();
		(string Name, string Version) hollow = default;
		(string Name, string Version) withoutVersion = (ECHO, null!);
		(string Name, string Version) withoutName = (null!, V1);

		// Act
		ArgumentException none = Assert.Throws<ArgumentException>(() => Step(services, new object(), PACK, OWNER_A, typeof(IAlphaSteps), []));
		ArgumentException empty = Assert.Throws<ArgumentException>(() => Step(services, new object(), PACK, OWNER_A, typeof(IAlphaSteps), [hollow]));
		ArgumentException unversioned = Assert.Throws<ArgumentException>(() => Step(services, new object(), PACK, OWNER_A, typeof(IAlphaSteps), [withoutVersion]));
		ArgumentException unnamed = Assert.Throws<ArgumentException>(() => Step(services, new object(), PACK, OWNER_A, typeof(IAlphaSteps), [withoutName]));

		// Assert
		Assert.Equal("names", none.ParamName);
		Assert.StartsWith(NO_NAMES, none.Message, StringComparison.Ordinal);
		Assert.Equal("names", empty.ParamName);
		Assert.StartsWith(MISSING_VALUE, empty.Message, StringComparison.Ordinal);
		Assert.Equal("names", unversioned.ParamName);
		Assert.StartsWith(MISSING_VALUE, unversioned.Message, StringComparison.Ordinal);
		Assert.Equal("names", unnamed.ParamName);
		Assert.StartsWith(MISSING_VALUE, unnamed.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a name that breaks the name policy is refused with the position of the name and the problems of the policy, before the engine is called, and that the names before it are not recorded either.
	/// </summary>
	[Fact]
	public void TryRegister_WithANameThatBreaksThePolicy_ThrowsArgumentException_AndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		int calls = 0;

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1), ("Acme/Bad", "v1")], register: () => calls++));
		bool afterwards = Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => calls++);

		// Assert
		Assert.Equal("names", exception.ParamName);
		Assert.StartsWith("The name at position 1 of the list is refused. The version must be V followed by a whole number without a leading zero, for example 'V1'.", exception.Message, StringComparison.Ordinal);
		Assert.True(afterwards);
		Assert.Equal(1, calls);
	}
}
