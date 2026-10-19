// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>
/// Guards that the approval inbox stays usable from Blazor WebAssembly: neither it nor anything it references, a package
/// included, may bring the ASP.NET Core shared framework, which a browser build cannot take.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class BrowserSafetyTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheInbox_DoesNotNeedTheAspNetCoreSharedFramework()
	{
		// A framework reference flows to every consumer, so it would show in this test host's runtime configuration.
		string runtimeConfiguration = Path.Combine(AppContext.BaseDirectory, $"{typeof(BrowserSafetyTests).Assembly.GetName().Name}.runtimeconfig.json");

		string content = File.ReadAllText(runtimeConfiguration);

		Assert.Contains("Microsoft.NETCore.App", content, StringComparison.Ordinal);
		Assert.DoesNotContain("Microsoft.AspNetCore.App", content, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheInbox_ReferencesNoAspNetCoreAssemblyButTheComponentsOnes()
	{
		Assembly inbox = typeof(WorkflowApprovalsUiModule).Assembly;
		HashSet<string> seen = new(StringComparer.Ordinal) { inbox.GetName().Name! };
		Queue<Assembly> pending = new([inbox]);
		List<string> aspNetCore = [];

		// The whole graph below the inbox, projects and packages alike; the walk does not go past an ASP.NET Core assembly.
		while (pending.TryDequeue(out Assembly? assembly))
		{
			foreach (AssemblyName reference in assembly.GetReferencedAssemblies())
			{
				string name = reference.Name!;
				if (!seen.Add(name) || name.StartsWith("System.", StringComparison.Ordinal))
				{
					continue;
				}

				if (name.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal))
				{
					aspNetCore.Add(name);
					continue;
				}

				pending.Enqueue(Assembly.Load(reference));
			}
		}

		Assert.Contains("Microsoft.AspNetCore.Components", aspNetCore);
		// Beside the components, only the authorization package their authorization support is built on, which runs in the browser.
		Assert.DoesNotContain(aspNetCore, static name => name != "Microsoft.AspNetCore.Authorization"
			&& !name.StartsWith("Microsoft.AspNetCore.Components", StringComparison.Ordinal));
	}
}
