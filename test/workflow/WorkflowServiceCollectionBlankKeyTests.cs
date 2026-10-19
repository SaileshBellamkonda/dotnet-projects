// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using GoldBull.Workflow.Engine;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow;

/// <summary>
/// Proves that a blank service key registers an unkeyed worker that reads the options given with it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowServiceCollectionBlankKeyTests
{
	/// <summary>Verifies that the options configured with a blank key reach the unkeyed worker.</summary>
	/// <param name="serviceKey">The blank key.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public async Task AddWorkflowWorker_WithABlankKey_ConfiguresTheUnkeyedWorker(string? serviceKey)
	{
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new ScriptedWorkflowStore());
		services.AddWorkflowWorker(serviceKey: serviceKey, configureOptions: options => options.MaxConcurrentSteps = 7);
		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(true))
		{
			Assert.Equal(7, provider.GetRequiredService<WorkflowWorker>().MaxConcurrentSteps);
		}
	}
}
