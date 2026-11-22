// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Tests of the equality of <see cref="DeviceTargetV2"/>: the tags are compared by their content, in any order.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceTargetEqualityTests
{
	private static DeviceTargetV2 Target(params (string Key, string Value)[] tags) =>
		new("sw01", "10.0.0.1", 22, "cisco_ios", "campus", "hq", "edge") { Tags = tags.ToDictionary(static tag => tag.Key, static tag => tag.Value) };

	/// <summary>Two targets with the same tags, added in another order, are equal and have the same hash code.</summary>
	[Fact]
	public void Equals_SameTagsInAnotherOrder_AreEqualWithEqualHashCodes()
	{
		// Arrange
		DeviceTargetV2 first = Target(("tier", "1"), ("owner", "netops"));
		DeviceTargetV2 second = Target(("owner", "netops"), ("tier", "1"));

		// Act & Assert
		Assert.Equal(first, second);
		Assert.True(first == second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>A target without tags equals another one without tags.</summary>
	[Fact]
	public void Equals_NoTags_AreEqual()
	{
		// Arrange
		DeviceTargetV2 first = Target();
		DeviceTargetV2 second = Target();

		// Act & Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>Another value, another key, an extra tag and a missing one each make the targets different.</summary>
	[Fact]
	public void Equals_DifferentTags_AreNotEqual()
	{
		// Arrange
		DeviceTargetV2 target = Target(("tier", "1"));

		// Act & Assert
		Assert.NotEqual(target, Target(("tier", "2")));
		Assert.NotEqual(target, Target(("Tier", "1")));
		Assert.NotEqual(target, Target(("tier", "1"), ("owner", "netops")));
		Assert.NotEqual(target, Target());
	}

	/// <summary>The other members still count, and nothing equals <see langword="null"/>.</summary>
	[Fact]
	public void Equals_DifferentMemberOrNull_IsNotEqual()
	{
		// Arrange
		DeviceTargetV2 target = Target(("tier", "1"));

		// Act & Assert
		Assert.NotEqual(target, target with { Name = "sw02" });
		Assert.NotEqual(target, target with { Host = "10.0.0.2" });
		Assert.NotEqual(target, target with { Port = null });
		Assert.NotEqual(target, target with { DeviceType = "arista_eos" });
		Assert.NotEqual(target, target with { ServiceKey = null });
		Assert.NotEqual(target, target with { Site = "dc" });
		Assert.NotEqual(target, target with { Role = "core" });
		Assert.False(target.Equals(null));
	}

	/// <summary>A payload can carry a null tag dictionary; such a target compares without throwing and differs from one with an empty dictionary.</summary>
	[Fact]
	public void Equals_NullTags_DoesNotThrow()
	{
		// Arrange
		DeviceTargetV2 first = Target() with { Tags = null! };
		DeviceTargetV2 second = Target() with { Tags = null! };

		// Act & Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.NotEqual(first, Target());
		Assert.NotEqual(Target(), first);
	}
}
