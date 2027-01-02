// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>The cases of format upgrades.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefinitionUpgraderTests
{
	/// <summary>An older definition goes through every step to the current version.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-008")]
	public void OlderVersion_IsUpgradedStepByStep()
	{
		DefinitionUpgrader upgrader = new(
			new Dictionary<int, Func<DashboardDefinition, DashboardDefinition>>
			{
				[1] = static definition => definition with { SchemaVersion = 2, Description = "two" },
				[2] = static definition => definition with { SchemaVersion = 3, Description = definition.Description + " three" },
			},
			currentVersion: 3);
		DashboardDefinition old = Fixtures.Definition();

		DefinitionUpgrade upgrade = upgrader.Upgrade(old);

		Assert.Equal(3, upgrade.Definition.SchemaVersion);
		Assert.Equal("two three", upgrade.Definition.Description);
		Assert.False(upgrade.IsReadOnly);
		Assert.Equal(1, old.SchemaVersion);
	}

	/// <summary>A current definition is left as it is.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-008")]
	public void CurrentVersion_IsUnchanged()
	{
		DashboardDefinition current = Fixtures.Definition();

		DefinitionUpgrade upgrade = new DefinitionUpgrader().Upgrade(current);

		Assert.Same(current, upgrade.Definition);
		Assert.False(upgrade.IsReadOnly);
	}

	/// <summary>A newer definition is not rewritten and cannot be saved.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-009")]
	public void NewerVersion_IsReadOnlyAndUnchanged()
	{
		DashboardDefinition newer = Fixtures.Definition() with { SchemaVersion = 2 };

		DefinitionUpgrade upgrade = new DefinitionUpgrader().Upgrade(newer);

		Assert.Same(newer, upgrade.Definition);
		Assert.True(upgrade.IsReadOnly);
	}
}
