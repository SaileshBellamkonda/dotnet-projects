// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of <see cref="ConfigFamilyId"/> when the name of a family the library does not know is close to the name of one it knows: a name that is one character off, or one character shorter, is a family of its own,
/// which maps to the flag of no family (only the shared patterns apply), and is never mistaken for the family it resembles.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigFamilyIdNearMissTests
{
	/// <summary>
	/// Verifies that a family whose name is one character off the name of the built-in family (<c>all</c>) or of a family that a vendor package names (<c>ios</c>, <c>iosxr</c>, <c>nxos</c>, <c>asa</c>), or one
	/// character shorter, applies only the shared patterns. There is a near miss for every length of those names and for every letter they begin with, and none of the names here is the name of a family the library knows.
	/// </summary>
	/// <param name="name">The name of the family.</param>
	[Theory]
	[InlineData("alx")]
	[InlineData("ixs")]
	[InlineData("dos")]
	[InlineData("qos")]
	[InlineData("iosxq")]
	[InlineData("nxoq")]
	[InlineData("qxos")]
	[InlineData("al")]
	public void ToFlags_FamilyThatIsOneCharacterOffAKnownFamily_IsNone(string name)
	{
		// Arrange
		ConfigFamilyId family = ConfigFamilyId.FromName(name);

		// Act
		ConfigFamily flags = family.ToFlags();

		// Assert
		Assert.Equal(ConfigFamily.None, flags);
	}
}
