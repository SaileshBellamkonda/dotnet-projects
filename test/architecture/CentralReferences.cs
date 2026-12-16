// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The references the shared build files inject into projects that never declare them, resolved per project name.
/// </summary>
internal sealed class CentralReferences
{
	private readonly ImmutableArray<CentralItem> _items;

	/// <summary>
	/// Initializes a new instance of the <see cref="CentralReferences"/> class.
	/// </summary>
	/// <param name="items">The injected items.</param>
	public CentralReferences(IEnumerable<CentralItem> items)
	{
		ArgumentNullException.ThrowIfNull(items);
		_items = [.. items];
	}

	/// <summary>
	/// Gets an injection set that contributes nothing.
	/// </summary>
	public static CentralReferences None { get; } = new([]);

	/// <summary>
	/// Creates an injection set whose items apply to every project.
	/// </summary>
	/// <param name="projects">The names of the injected projects.</param>
	/// <param name="packages">The ids of the injected packages.</param>
	/// <returns>The injection set.</returns>
	public static CentralReferences Unconditional(IEnumerable<string> projects, IEnumerable<string> packages)
	{
		ArgumentNullException.ThrowIfNull(projects);
		ArgumentNullException.ThrowIfNull(packages);

		return new([
			.. projects.Select(static name => new CentralItem(true, name, [])),
			.. packages.Select(static id => new CentralItem(false, id, [])),
		]);
	}

	/// <summary>
	/// Gets the projects injected into <paramref name="projectName"/>.
	/// </summary>
	/// <param name="projectName">The project the items are injected into.</param>
	/// <returns>The names of the injected projects.</returns>
	public IEnumerable<string> ProjectsFor(string projectName) => ItemsFor(projectName, isProject: true);

	/// <summary>
	/// Gets the packages injected into <paramref name="projectName"/>.
	/// </summary>
	/// <param name="projectName">The project the items are injected into.</param>
	/// <returns>The injected package ids.</returns>
	public IEnumerable<string> PackagesFor(string projectName) => ItemsFor(projectName, isProject: false);

	private IEnumerable<string> ItemsFor(string projectName, bool isProject) => _items
		.Where(item => item.IsProject == isProject
			&& item.Conditions.All(condition => MSBuildConditionEvaluator.AppliesTo(condition, projectName)))
		.Select(static item => item.Include)
		.Distinct(StringComparer.OrdinalIgnoreCase);
}
