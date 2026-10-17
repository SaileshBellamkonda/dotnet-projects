// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// Guards the two things that make the server half a unit of its own: it brings the ASP.NET Core shared framework,
/// and it reaches neither the component kit nor the shell, so another shell can use it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class DependencyBoundaryTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheServerHalf_BringsTheAspNetCoreSharedFramework()
	{
		// Also the positive control of the browser-safety tests: a framework reference of a referenced library does show
		// here. That the server half itself declares it is checked on the project files by the architecture tests.
		string runtimeConfiguration = Path.Combine(AppContext.BaseDirectory, $"{typeof(DependencyBoundaryTests).Assembly.GetName().Name}.runtimeconfig.json");

		string content = File.ReadAllText(runtimeConfiguration);

		Assert.Contains("Microsoft.AspNetCore.App", content, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheServerHalf_DependsOnNeitherTheComponentKitNorTheShell()
	{
		// The dependency file of this test host lists, per referenced library, what that library itself depends on.
		string dependencyFile = Path.Combine(AppContext.BaseDirectory, $"{typeof(DependencyBoundaryTests).Assembly.GetName().Name}.deps.json");
		using JsonDocument document = JsonDocument.Parse(File.ReadAllText(dependencyFile));
		string runtimeTarget = document.RootElement.GetProperty("runtimeTarget").GetProperty("name").GetString()!;
		JsonProperty library = document.RootElement.GetProperty("targets").GetProperty(runtimeTarget).EnumerateObject()
			.Single(static entry => entry.Name.StartsWith("GoldBull.Ui.Shell.Server/", StringComparison.Ordinal));

		List<string> dependencies = [.. library.Value.GetProperty("dependencies").EnumerateObject().Select(static dependency => dependency.Name)];

		Assert.Contains("GoldBull.Ui.Abstractions", dependencies);
		Assert.DoesNotContain("GoldBull.Ui", dependencies);
		Assert.DoesNotContain("GoldBull.Ui.Shell", dependencies);
	}
}
