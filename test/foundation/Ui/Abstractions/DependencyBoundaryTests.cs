// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Guards what a consumer of <c>Ui.Abstractions</c> takes with it: nothing beyond the base class library.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class DependencyBoundaryTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheContracts_DependOnNothing()
	{
		// The dependency file of this test host lists, per referenced library, what that library itself depends on.
		string dependencyFile = Path.Combine(AppContext.BaseDirectory, $"{typeof(DependencyBoundaryTests).Assembly.GetName().Name}.deps.json");
		using JsonDocument document = JsonDocument.Parse(File.ReadAllText(dependencyFile));
		string runtimeTarget = document.RootElement.GetProperty("runtimeTarget").GetProperty("name").GetString()!;
		JsonProperty library = document.RootElement.GetProperty("targets").GetProperty(runtimeTarget).EnumerateObject()
			.Single(static entry => entry.Name.StartsWith("GoldBull.Ui.Abstractions/", StringComparison.Ordinal));

		List<string> dependencies = library.Value.TryGetProperty("dependencies", out JsonElement declared)
			? [.. declared.EnumerateObject().Select(static dependency => dependency.Name)]
			: [];

		Assert.Empty(dependencies);
	}
}
