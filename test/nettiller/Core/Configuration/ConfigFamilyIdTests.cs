// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of <see cref="ConfigFamilyId"/>: the well-known families, the default value, the name rules of a custom family, equality, and the mapping to the families the built-in patterns are written for.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigFamilyIdTests
{
	// The names of the statics of ConfigFamilyId, which are also the names of the flags they map to.
	private static readonly string[] _wellKnownNames = ["All", "None"];

	/// <summary>Gets the names of the well-known families, which are also the names of the flags they map to, for theory data.</summary>
	public static TheoryData<string> WellKnown { get; } = [.. _wellKnownNames];

	private static ConfigFamilyId Of(string wellKnown) => wellKnown switch
	{
		"All" => ConfigFamilyId.All,
		"None" => ConfigFamilyId.None,
		_ => throw new ArgumentOutOfRangeException(nameof(wellKnown)),
	};

	/// <summary>
	/// Verifies that the value a struct has before anything is assigned is the family that applies every pattern, which is also the default of a platform description.
	/// </summary>
	[Fact]
	public void Default_IsAll()
	{
		// Arrange & Act
		ConfigFamilyId unassigned = default;

		// Assert
		Assert.Equal(ConfigFamilyId.All, unassigned);
		Assert.Equal("all", unassigned.Name);
		Assert.Equal(ConfigFamilyId.All, new PlatformDescriptor { Name = "acme_os" }.ConfigFamily);
	}

	/// <summary>
	/// Verifies that every well-known family maps to the flag of the family the built-in patterns are written for, and that the names of the well-known families are distinct.
	/// </summary>
	/// <param name="wellKnown">The name of the static, which is also the name of the flag.</param>
	[Theory]
	[MemberData(nameof(WellKnown))]
	public void ToFlags_OfAWellKnownFamily_IsTheMatchingFlag(string wellKnown)
	{
		// Arrange
		ConfigFamilyId family = Of(wellKnown);

		// Act
		ConfigFamily flags = family.ToFlags();

		// Assert
		Assert.Equal(Enum.Parse<ConfigFamily>(wellKnown), flags);
	}

	/// <summary>
	/// Verifies that the well-known families have distinct names.
	/// </summary>
	[Fact]
	public void Name_OfTheWellKnownFamilies_IsDistinct()
	{
		// Arrange
		string[] names = [.. _wellKnownNames.Select(static wellKnown => Of(wellKnown).Name)];

		// Act
		int distinct = names.Distinct(StringComparer.Ordinal).Count();

		// Assert
		Assert.Equal(names.Length, distinct);
	}

	/// <summary>
	/// Verifies that a family made from the name of a well-known family is that family, so a family read from text equals the static.
	/// </summary>
	/// <param name="wellKnown">The name of the static.</param>
	[Theory]
	[MemberData(nameof(WellKnown))]
	public void FromName_WithTheNameOfAWellKnownFamily_IsEqualToTheStatic(string wellKnown)
	{
		// Arrange
		ConfigFamilyId family = Of(wellKnown);

		// Act
		ConfigFamilyId rebuilt = ConfigFamilyId.FromName(family.Name);

		// Assert
		Assert.Equal(family, rebuilt);
		Assert.Equal(family.GetHashCode(), rebuilt.GetHashCode());
		Assert.Equal(family.ToFlags(), rebuilt.ToFlags());
		Assert.Equal(family.Name, family.ToString());
	}

	/// <summary>
	/// Verifies that the name of a family whose patterns live in a vendor package (<c>vrp</c>, the family of the Huawei platforms, <c>eos</c>, the family of the Arista platform, and <c>ios</c>, <c>iosxr</c>, <c>nxos</c> and <c>asa</c>, the families of the Cisco
	/// platforms) is a name the core does not know: it maps to no built-in flag, so it applies only the patterns common to every platform until the package puts its own rules in force.
	/// </summary>
	/// <param name="name">The name of the family.</param>
	[Theory]
	[InlineData("vrp")]
	[InlineData("eos")]
	[InlineData("ios")]
	[InlineData("iosxr")]
	[InlineData("nxos")]
	[InlineData("asa")]
	public void ToFlags_OfTheNameOfAFamilyThatLivesInAVendorPackage_IsNone(string name)
	{
		// Arrange
		ConfigFamilyId vendorFamily = ConfigFamilyId.FromName(name);

		// Act
		ConfigFamily flags = vendorFamily.ToFlags();

		// Assert
		Assert.Equal(ConfigFamily.None, flags);
		Assert.Equal(name, vendorFamily.Name);
		Assert.NotEqual(ConfigFamilyId.All, vendorFamily);
		Assert.NotEqual(ConfigFamilyId.None, vendorFamily);
	}

	/// <summary>
	/// Verifies that the name of the family VyOS had before its platform moved into the Vyos package (<c>vyos</c>) is a name the core does not know any more: it maps to no built-in flag and is not the family without patterns of its own, so it applies only the patterns common to every platform.
	/// </summary>
	[Fact]
	public void ToFlags_OfTheNameOfTheFamilyVyosHadInTheCore_IsNone()
	{
		// Arrange
		ConfigFamilyId formerFamily = ConfigFamilyId.FromName("vyos");

		// Act
		ConfigFamily flags = formerFamily.ToFlags();

		// Assert
		Assert.Equal(ConfigFamily.None, flags);
		Assert.Equal("vyos", formerFamily.Name);
		Assert.NotEqual(ConfigFamilyId.None, formerFamily);
		Assert.NotEqual(ConfigFamilyId.All, formerFamily);
	}

	/// <summary>
	/// Verifies that a family the library does not know keeps its name, is not equal to a well-known family, and has no patterns of its own: only the patterns common to every platform apply, as for <see cref="ConfigFamilyId.None"/>.
	/// </summary>
	[Fact]
	public void FromName_WithACustomName_KeepsTheNameAndMapsToNoBuiltInFamily()
	{
		// Arrange & Act
		ConfigFamilyId custom = ConfigFamilyId.FromName("acme_os");

		// Assert
		Assert.Equal("acme_os", custom.Name);
		Assert.NotEqual(ConfigFamilyId.All, custom);
		Assert.NotEqual(ConfigFamilyId.None, custom);
		Assert.Equal(ConfigFamily.None, custom.ToFlags());
		Assert.Equal(ConfigFamilyId.FromName("acme_os"), custom);
	}

	/// <summary>
	/// Verifies that a name must follow the grammar of a platform name (lower case letters, digits and underscores, starting with a letter), so an id is as simple as the names it is written next to.
	/// </summary>
	/// <param name="name">The invalid name.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("Ios")]
	[InlineData("1ios")]
	[InlineData("_ios")]
	[InlineData("ios-xr")]
	[InlineData("io s")]
	[InlineData(" ios")]
	public void FromName_WithAnInvalidName_Throws(string? name)
	{
		// Arrange & Act
		ArgumentException exception = Assert.ThrowsAny<ArgumentException>(() => ConfigFamilyId.FromName(name!));

		// Assert
		Assert.Equal("name", exception.ParamName);
	}
}
