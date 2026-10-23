// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="FeatureNames.WithFingerprint"/>: the name that a type gets when another type already holds the name it would have had, ending in a hyphen and a fingerprint of the type and of the attempt.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureNamesFingerprintTests
{
	private const int MAX_LENGTH = 64;

	/// <summary>
	/// Verifies that the name is kept and ended in a hyphen and the fingerprint of the attempt and of the assembly-qualified name of the type. The expected text is derived from the assembly-qualified name and not written out,
	/// because that name carries the version of the assembly; the fingerprint itself is pinned by the literal vectors of <see cref="DriverFeatureKeys.Fingerprint"/> and by the literal names below.
	/// </summary>
	[Fact]
	public void WithFingerprint_WithATypeOfAnAssembly_EndsTheNameInTheFingerprintOfTheAssemblyQualifiedName()
	{
		// Arrange
		Type type = typeof(FeatureNamesFingerprintTests);

		// Act
		string name = FeatureNames.WithFingerprint("sink", type, 0);

		// Assert
		Assert.Equal("sink-" + DriverFeatureKeys.Fingerprint($"0|{type.AssemblyQualifiedName}"), name);
		Assert.True(FeatureNames.IsValidName(name));
	}

	/// <summary>
	/// Verifies that another attempt gives another name for the same type, and that the same attempt gives the same name on every call, which a name that appears in a log must.
	/// </summary>
	[Fact]
	public void WithFingerprint_WithAnotherAttempt_ReturnsAnotherNameAndTheSameAttemptTheSameName()
	{
		// Arrange
		Type type = typeof(string);

		// Act
		string first = FeatureNames.WithFingerprint("sink", type, 0);
		string again = FeatureNames.WithFingerprint("sink", type, 0);
		string second = FeatureNames.WithFingerprint("sink", type, 1);

		// Assert
		Assert.Equal(first, again);
		Assert.NotEqual(first, second);
	}

	/// <summary>
	/// Verifies that two types that share a simple name get different names, which is what the fingerprint is for.
	/// </summary>
	[Fact]
	public void WithFingerprint_WithTwoTypesOfOneSimpleName_ReturnsDifferentNames()
	{
		// Arrange
		Type closedOverInt = typeof(List<int>);
		Type closedOverString = typeof(List<string>);

		// Act
		string first = FeatureNames.WithFingerprint(FeatureNames.OfType(closedOverInt), closedOverInt, 0);
		string second = FeatureNames.WithFingerprint(FeatureNames.OfType(closedOverString), closedOverString, 0);

		// Assert
		Assert.NotEqual(first, second);
		Assert.StartsWith("List_1-", first, StringComparison.Ordinal);
		Assert.StartsWith("List_1-", second, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a type with no assembly-qualified name, which a custom type can be, is told apart by its full name. This is a defensive path: the types the library names are runtime types of generic verbs, which always
	/// have an assembly-qualified name, so no current caller reaches it. The expected name is a literal: <c>sink-</c> and the fingerprint of the text <c>0|Contoso.Odd</c> (FNV-1a, 32 bits).
	/// </summary>
	[Fact]
	public void WithFingerprint_WithATypeThatHasNoAssemblyQualifiedName_UsesItsFullName()
	{
		// Arrange
		Type type = new FullNameOnlyType();

		// Act
		string name = FeatureNames.WithFingerprint("sink", type, 0);

		// Assert
		Assert.Equal("sink-3c1eae53", name);
	}

	/// <summary>
	/// Verifies that a type with neither an assembly-qualified name nor a full name, which a generic type parameter is, is told apart by its simple name. This is a defensive path like the one above, and no current caller reaches it.
	/// The expected name is a literal: <c>sink-</c> and the fingerprint of the text <c>2|T</c> (FNV-1a, 32 bits).
	/// </summary>
	[Fact]
	public void WithFingerprint_WithATypeThatHasNoFullName_UsesItsSimpleName()
	{
		// Arrange
		Type parameter = typeof(List<>).GetGenericArguments()[0];

		// Act
		string name = FeatureNames.WithFingerprint("sink", parameter, 2);

		// Assert
		Assert.Null(parameter.FullName);
		Assert.Equal("sink-5f53768d", name);
	}

	/// <summary>
	/// Verifies that a name which leaves no room for the hyphen and the eight digits is cut so that the whole name is 64 characters, and that a name which still fits is kept.
	/// </summary>
	[Fact]
	public void WithFingerprint_WithANameThatLeavesNoRoomForTheSuffix_CutsTheNameToFitTheBound()
	{
		// Arrange
		string fits = new('a', MAX_LENGTH - 9);
		string tooLong = new('a', MAX_LENGTH);

		// Act
		string kept = FeatureNames.WithFingerprint(fits, typeof(string), 0);
		string cut = FeatureNames.WithFingerprint(tooLong, typeof(string), 0);

		// Assert
		Assert.Equal(MAX_LENGTH, kept.Length);
		Assert.StartsWith(fits + "-", kept, StringComparison.Ordinal);
		Assert.Equal(MAX_LENGTH, cut.Length);
		Assert.StartsWith(fits + "-", cut, StringComparison.Ordinal);
		Assert.Equal(kept, cut);
		Assert.True(FeatureNames.IsValidName(cut));
	}

	/// <summary>
	/// Verifies that a missing name or type is a null argument that names the parameter.
	/// </summary>
	[Fact]
	public void WithFingerprint_WithoutANameOrAType_Throws()
	{
		// Act and Assert
		Assert.Equal("name", Assert.Throws<ArgumentNullException>(static () => FeatureNames.WithFingerprint(null!, typeof(string), 0)).ParamName);
		Assert.Equal("type", Assert.Throws<ArgumentNullException>(static () => FeatureNames.WithFingerprint("sink", null!, 0)).ParamName);
	}

	/// <summary>A type that has a full name but no assembly-qualified name, which no runtime type is but a custom type can report.</summary>
	private sealed class FullNameOnlyType() : System.Reflection.TypeDelegator(typeof(object))
	{
		public override string? AssemblyQualifiedName => null;

		public override string? FullName => "Contoso.Odd";
	}
}
