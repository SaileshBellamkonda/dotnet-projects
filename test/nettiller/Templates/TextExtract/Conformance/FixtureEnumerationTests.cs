// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Bundle;

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Tests of how fixtures are discovered. A fixture is a <c>.raw</c> file with a <c>.yml</c> beside it, found two directories below the root. The
/// first directory names the platform and the second names the command, once its underscores have been turned into blanks. Scripts at the root and
/// everything else that does not follow the layout fall outside that rule.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FixtureEnumerationTests
{
	private static void Touch(TemporaryDirectory directory, string relativePath) => directory.WriteBytes(relativePath, []);

	/// <summary>The rule over a tree shaped like the real one: only the pairs two levels below the root are fixtures, in ordinal order.</summary>
	[Fact]
	public void Enumerate_TreeWithEverythingTheRuleExcludes_YieldsOnlyThePairsAtFixtureDepth()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		Touch(directory, "__init__.py");
		Touch(directory, "stray_at_root.raw");
		Touch(directory, "stray_at_root.yml");
		Touch(directory, "cisco_ios/show_version/one.raw");
		Touch(directory, "cisco_ios/show_version/one.yml");
		Touch(directory, "cisco_ios/show_version/two.raw");
		Touch(directory, "cisco_ios/show_version/two.yml");
		Touch(directory, "cisco_ios/show_version/lonely.raw");
		Touch(directory, "cisco_ios/show_version/orphan.yml");
		Touch(directory, "cisco_ios/show_version/backup.raw.bak");
		Touch(directory, "cisco_ios/show_version/backup.yml");
		Touch(directory, "cisco_ios/show_ip_route/a.raw");
		Touch(directory, "cisco_ios/show_ip_route/a.yml");
		Touch(directory, "cisco_ios/stray_in_platform.raw");
		Touch(directory, "cisco_ios/stray_in_platform.yml");
		Touch(directory, "cisco_ios/show_x/deeper/x.raw");
		Touch(directory, "cisco_ios/show_x/deeper/x.yml");
		Touch(directory, "juniper_junos/show_interfaces_terse/b.raw");
		Touch(directory, "juniper_junos/show_interfaces_terse/b.yml");
		Touch(directory, "Zeta/show_z/z.raw");
		Touch(directory, "Zeta/show_z/z.yml");
		Touch(directory, "mocks/cisco_ios/show_mac-address-table/show_mac1.raw");
		Touch(directory, "mocks/expected/parsed_sample.yml");
		Touch(directory, "mocks/load/glob/parsed_sample1.yml");

		// Act
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(directory.FullPath);

		// Assert
		Assert.Equal(
			[
				"Zeta/show_z/z",
				"cisco_ios/show_ip_route/a",
				"cisco_ios/show_version/one",
				"cisco_ios/show_version/two",
				"juniper_junos/show_interfaces_terse/b",
			],
			[.. fixtures.Select(static fixture => fixture.Id)]);
	}

	/// <summary>A directory named <c>mocks</c> is not special-cased: if its content fits the rule it is enumerated.</summary>
	[Fact]
	public void Enumerate_MocksDirectoryThatFitsTheRule_IsEnumeratedLikeAnyOther()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		Touch(directory, "mocks/show_x/case.raw");
		Touch(directory, "mocks/show_x/case.yml");

		// Act
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(directory.FullPath);

		// Assert
		Assert.Equal(["mocks/show_x/case"], [.. fixtures.Select(static fixture => fixture.Id)]);
	}

	/// <summary>A tree without a fixture is an empty enumeration.</summary>
	[Fact]
	public void Enumerate_EmptyTree_YieldsNothing()
	{
		// Arrange
		using TemporaryDirectory directory = new();

		// Act
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(directory.FullPath);

		// Assert
		Assert.Empty(fixtures);
	}

	/// <summary>A root that does not exist is an error, not an empty enumeration: a misspelled variable must not pass for a tree without fixtures.</summary>
	[Fact]
	public void Enumerate_MissingRoot_Throws()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		string missing = Path.Combine(directory.FullPath, "missing");

		// Act & Assert
		Assert.Throws<DirectoryNotFoundException>(() => FixtureEnumerator.Enumerate(missing));
	}

	/// <summary>A blank root is refused with the name of the parameter.</summary>
	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	public void Enumerate_BlankRoot_ThrowsArgumentException(string root)
	{
		// Arrange & Act
		ArgumentException exception = Assert.ThrowsAny<ArgumentException>(() => FixtureEnumerator.Enumerate(root));

		// Assert
		Assert.Equal("root", exception.ParamName);
	}

	/// <summary>The platform is the first directory, the command is the second with underscores replaced by blanks (a hyphen stays), and the paths follow the layout.</summary>
	[Fact]
	public void Enumerate_Fixture_HasPlatformCommandAndPaths()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		Touch(directory, "cisco_ios/show_mac-address-table/show_mac1.raw");
		Touch(directory, "cisco_ios/show_mac-address-table/show_mac1.yml");

		// Act
		ConformanceFixture fixture = Assert.Single(FixtureEnumerator.Enumerate(directory.FullPath));

		// Assert
		Assert.Equal("cisco_ios", fixture.Platform);
		Assert.Equal("show_mac-address-table", fixture.CommandDirectory);
		Assert.Equal("show mac-address-table", fixture.Command);
		Assert.Equal("show_mac1", fixture.Name);
		Assert.Equal("cisco_ios/show_mac-address-table/show_mac1", fixture.Id);
		Assert.Equal(Path.Combine(directory.FullPath, "cisco_ios", "show_mac-address-table", "show_mac1.raw"), fixture.RawPath);
		Assert.Equal(Path.Combine(directory.FullPath, "cisco_ios", "show_mac-address-table", "show_mac1.yml"), fixture.ExpectedPath);
	}

	/// <summary>A fixture is rebuilt from its identifier with the same parts.</summary>
	[Fact]
	public void FromId_Identifier_RebuildsTheFixture()
	{
		// Arrange & Act
		ConformanceFixture fixture = ConformanceFixture.FromId("root", "juniper_junos/show_interfaces_terse/b");

		// Assert
		Assert.Equal(new ConformanceFixture("root", "juniper_junos", "show_interfaces_terse", "b"), fixture);
		Assert.Equal("show interfaces terse", fixture.Command);
	}

	/// <summary>An identifier that is not three plain parts is refused, so a crafted identifier cannot leave the tree.</summary>
	[Theory]
	[InlineData("only/two")]
	[InlineData("a/b/c/d")]
	[InlineData("a//c")]
	[InlineData("../b/c")]
	[InlineData("a/./c")]
	[InlineData("a/b/c:d")]
	[InlineData("a/b\\x/c")]
	public void FromId_IdentifierWithoutThreePlainParts_ThrowsArgumentException(string id)
	{
		// Arrange & Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => ConformanceFixture.FromId("root", id));

		// Assert
		Assert.Equal("id", exception.ParamName);
	}

	/// <summary>The platform filter keeps the fixtures whose first directory is one of the names exactly: a folder that only resembles a listed name, or that a catalog entry would still match, stays out.</summary>
	[Fact]
	public void Enumerate_WithPlatforms_YieldsOnlyTheFixturesOfThoseFolders()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		Touch(directory, "cisco_asa/show_version/a.raw");
		Touch(directory, "cisco_asa/show_version/a.yml");
		Touch(directory, "cisco_ftd/show_version/b.raw");
		Touch(directory, "cisco_ftd/show_version/b.yml");
		Touch(directory, "cisco_ios/show_version/c.raw");
		Touch(directory, "cisco_ios/show_version/c.yml");
		Touch(directory, "cisco_ios_xe/show_version/d.raw");
		Touch(directory, "cisco_ios_xe/show_version/d.yml");
		// No folder of the same name in lower case exists, which Windows would take for the same one.
		Touch(directory, "Cisco_NXOS/show_version/e.raw");
		Touch(directory, "Cisco_NXOS/show_version/e.yml");
		HashSet<string> platforms = ["cisco_asa", "cisco_ios", "cisco_nxos"];

		// Act
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(directory.FullPath, platforms);

		// Assert
		Assert.Equal(["cisco_asa/show_version/a", "cisco_ios/show_version/c"], fixtures.Select(static fixture => fixture.Id).ToArray());
	}

	/// <summary>No listed platform leaves no fixture, and a missing set of platforms is refused.</summary>
	[Fact]
	public void Enumerate_WithPlatforms_NoPlatformsYieldsNothingAndNullIsRefused()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		Touch(directory, "cisco_ios/show_version/c.raw");
		Touch(directory, "cisco_ios/show_version/c.yml");

		// Act
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(directory.FullPath, new HashSet<string>());

		// Assert
		Assert.Empty(fixtures);
		Assert.Throws<ArgumentNullException>(() => FixtureEnumerator.Enumerate(directory.FullPath, null!));
	}

	/// <summary>Every curated fixture belongs to a listed platform, so none of them is a case whose templates the vendor packs do not keep.</summary>
	[Fact]
	public void Enumerate_CuratedTree_HoldsFixturesOfListedPlatformsOnly()
	{
		// Arrange
		HashSet<string> platforms = FixturePlatforms.Names();

		// Act
		IReadOnlyList<ConformanceFixture> all = FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory);
		IReadOnlyList<ConformanceFixture> listed = FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory, platforms);

		// Assert
		Assert.NotEmpty(all);
		Assert.Equal(all.Select(static fixture => fixture.Id).ToArray(), listed.Select(static fixture => fixture.Id).ToArray());
	}

	/// <summary>The curated tree that the project copies next to the test assembly exists and is enumerated in ordinal order.</summary>
	[Fact]
	public void Enumerate_CuratedTree_IsInOrdinalOrder()
	{
		// Arrange & Act
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory);

		// Assert
		string[] ids = [.. fixtures.Select(static fixture => fixture.Id)];
		string[] sorted = [.. ids.Order(StringComparer.Ordinal)];
		Assert.NotEmpty(ids);
		Assert.Equal(sorted, ids);
	}
}
