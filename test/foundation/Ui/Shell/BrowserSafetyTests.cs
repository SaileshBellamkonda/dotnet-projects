// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell;

/// <summary>
/// Guards that the shell stays usable from Blazor WebAssembly: neither it nor anything it references, a package
/// included, may bring the ASP.NET Core shared framework, which a browser build cannot take.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class BrowserSafetyTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheShell_DoesNotNeedTheAspNetCoreSharedFramework()
	{
		// A framework reference flows to every consumer, so it would show in this test host's runtime configuration.
		string runtimeConfiguration = Path.Combine(AppContext.BaseDirectory, $"{typeof(BrowserSafetyTests).Assembly.GetName().Name}.runtimeconfig.json");

		string content = File.ReadAllText(runtimeConfiguration);

		Assert.Contains("Microsoft.NETCore.App", content, StringComparison.Ordinal);
		Assert.DoesNotContain("Microsoft.AspNetCore.App", content, StringComparison.Ordinal);
	}
}
