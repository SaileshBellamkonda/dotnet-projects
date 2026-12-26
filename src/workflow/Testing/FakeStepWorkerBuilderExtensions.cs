// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>Registers fakes for steps that are known only by name.</summary>
public static class FakeStepWorkerBuilderExtensions
{
	/// <summary>Registers a function that runs in place of the step of a name and version.</summary>
	/// <typeparam name="TResult">The type of the result of the step.</typeparam>
	/// <param name="builder">The builder of the worker.</param>
	/// <param name="name">The name the workflow schedules the step under.</param>
	/// <param name="version">The version the workflow schedules the step under.</param>
	/// <param name="fake">
	/// Returns the result of the step itself, not a task. What it throws fails the step, as an exception of a real step
	/// does, so a retry policy of the workflow applies.
	/// </param>
	/// <returns>The <paramref name="builder"/>.</returns>
	/// <remarks>
	/// <para>
	/// A name and version can be registered once. A fake therefore cannot stand beside a registration of the same step,
	/// such as a whole step library: a step library that registers its steps under its own name refuses the second
	/// registration at once, and any other duplicate is refused when the environment starts.
	/// </para>
	/// <para>
	/// To fake a step of an annotated step interface that is registered, register a fake implementation of the interface
	/// with <see cref="WorkflowTestEnvironmentOptions.ConfigureServices"/> instead.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="fake"/> is <see langword="null"/>.</exception>
	public static IWorkflowWorkerBuilder AddFakeStep<TResult>(this IWorkflowWorkerBuilder builder, string name, string version, Func<StepCall, TResult> fake)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(fake);

		return builder.AddStep(_ => new FakeStep<TResult>(name, version, fake), name, version);
	}

	private sealed class FakeStep<TResult>(string name, string version, Func<StepCall, TResult> fake) : StepDefinition
	{
		public override Task<string?> Run(StepRunContext context, string? input)
		{
			TResult result = fake(new StepCall(name, version, input, context.Instance.InstanceId));
			return Task.FromResult(context.PayloadSerializer.Serialize(result));
		}
	}
}
