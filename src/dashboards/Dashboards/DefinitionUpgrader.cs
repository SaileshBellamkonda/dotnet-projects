// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>Brings a definition of an older format to the current one, one pure step per version.</summary>
public sealed class DefinitionUpgrader
{
	private readonly IReadOnlyDictionary<int, Func<DashboardDefinition, DashboardDefinition>> _steps;
	private readonly int _currentVersion;

	/// <summary>Initializes a new instance of the <see cref="DefinitionUpgrader"/> class with the steps of this version.</summary>
	/// <remarks>Version 1 is the first format, so there are no steps yet.</remarks>
	public DefinitionUpgrader()
		: this(new Dictionary<int, Func<DashboardDefinition, DashboardDefinition>>(), DashboardDefinition.CURRENT_SCHEMA_VERSION)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DefinitionUpgrader"/> class.</summary>
	/// <param name="steps">The step from each older version, by that version. A step returns a new definition of the next version.</param>
	/// <param name="currentVersion">The version the steps lead to.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="steps"/> is <see langword="null"/>.</exception>
	public DefinitionUpgrader(IReadOnlyDictionary<int, Func<DashboardDefinition, DashboardDefinition>> steps, int currentVersion)
	{
		ArgumentNullException.ThrowIfNull(steps);
		_steps = steps;
		_currentVersion = currentVersion;
	}

	/// <summary>Upgrades a definition. A newer one is returned as it is.</summary>
	/// <param name="definition">The definition as read.</param>
	/// <returns>The definition and whether it is read-only.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="definition"/> is <see langword="null"/>.</exception>
	public DefinitionUpgrade Upgrade(DashboardDefinition definition)
	{
		ArgumentNullException.ThrowIfNull(definition);

		while (definition.SchemaVersion < _currentVersion && _steps.TryGetValue(definition.SchemaVersion, out Func<DashboardDefinition, DashboardDefinition>? step))
		{
			definition = step(definition);
		}

		return new DefinitionUpgrade(definition, definition.SchemaVersion > _currentVersion);
	}
}
