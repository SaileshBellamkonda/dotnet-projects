// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>Says what a registry registration no longer holds after it was made to fit.</summary>
internal static class RegistryOmissions
{
	// A warning names this many and counts the others, so that one start cannot write an entry of any size.
	private const int NAMED = 20;

	/// <summary>Lists the definitions, steps and schemas that are left out.</summary>
	/// <param name="built">The registration as the worker built it.</param>
	/// <param name="fitted">The registration as the registry accepts it.</param>
	/// <returns>What is left out, by name, or <see langword="null"/> when nothing is.</returns>
	public static string? Describe(WorkflowWorkerRegistration built, WorkflowWorkerRegistration fitted)
	{
		Dictionary<(WorkflowDefinitionKind Kind, string Name, string? Version), (string? Input, string? Output)> definitions = [];
		foreach (WorkflowDefinitionDescriptor definition in fitted.Definitions)
		{
			definitions[(definition.Kind, definition.Name, definition.Version)] = (definition.InputSchema, definition.OutputSchema);
		}

		Dictionary<(string Name, string Version), (string? Input, string? Output)> steps = [];
		foreach (WorkflowStepDescriptor step in fitted.Steps)
		{
			steps[(step.Name, step.Version)] = (step.InputSchema, step.OutputSchema);
		}

		List<string> omitted = [];
		foreach (WorkflowDefinitionDescriptor definition in built.Definitions)
		{
			string kind = definition.Kind == WorkflowDefinitionKind.Entity ? "entity" : "workflow";
			string what = definition.Version is null ? $"{kind} '{definition.Name}'" : $"{kind} '{definition.Name}' version '{definition.Version}'";
			bool kept = definitions.TryGetValue((definition.Kind, definition.Name, definition.Version), out (string? Input, string? Output) schemas);
			Add(omitted, what, kept, (definition.InputSchema, definition.OutputSchema), schemas);
		}

		foreach (WorkflowStepDescriptor step in built.Steps)
		{
			bool kept = steps.TryGetValue((step.Name, step.Version), out (string? Input, string? Output) schemas);
			Add(omitted, $"step '{step.Name}' version '{step.Version}'", kept, (step.InputSchema, step.OutputSchema), schemas);
		}

		if (omitted.Count == 0)
		{
			return null;
		}

		string named = string.Join("; ", omitted.Take(NAMED));
		return omitted.Count > NAMED
			? string.Create(CultureInfo.InvariantCulture, $"{named}; and {omitted.Count - NAMED} more")
			: named;
	}

	private static void Add(List<string> omitted, string what, bool kept, (string? Input, string? Output) built, (string? Input, string? Output) fitted)
	{
		if (!kept)
		{
			omitted.Add(what);
			return;
		}

		if (built.Input is not null && fitted.Input is null)
		{
			omitted.Add("input schema of " + what);
		}

		if (built.Output is not null && fitted.Output is null)
		{
			omitted.Add("output schema of " + what);
		}
	}
}
