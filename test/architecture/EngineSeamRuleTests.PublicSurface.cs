// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class EngineSeamRuleTests
{
	#region Public surface

	/// <summary>
	/// Verifies what the surface reading counts as exported on fixtures: the public types, and the protected types of an exported class or record that can be derived from, with the namespace; the public members, the protected members of a
	/// class or record that can be derived from (not of a sealed one), the implicit members of an exported interface, the members of an enumeration and the parameters of a positional record, by name; and nothing that is internal, private,
	/// explicitly implemented, inside an internal type or declared by the compiler. The pieces of a partial type are joined.
	/// </summary>
	[Fact]
	public void ExportedSurface_ShouldListExportedTypesAndMemberNamesOnly()
	{
		// Arrange
		CSharpSourceFile members = CSharpSourceFile.Parse(
			"Probe/Options.cs",
			"""
			namespace Probe.Surface;

			public sealed class Options : IDisposable
			{
				public const int LIMIT = 5;
				public static readonly string Name = "x";
				public int Size { get; set; }
				public event EventHandler? Changed;
				public Options() { }
				protected Options(int size) { }
				protected void Guard() { }
				public int First, Second;
				public event EventHandler Custom { add { } remove { } }
				internal int Hidden { get; set; }
				private int _secret;
				public int this[int index] => index;
				public static Options operator +(Options a, Options b) => a;
				public static implicit operator int(Options value) => 0;
				public void Run() { }
				public void Run(int times) { }
				void IDisposable.Dispose() { }
				public class Nested { public int Depth { get; } }
				protected class ProtectedNested { public int Width { get; } }
				private class Secret { public int Never { get; } }
			}
			""");
		CSharpSourceFile shapes = CSharpSourceFile.Parse(
			"Probe/Shapes.cs",
			"""
			namespace Probe.Surface
			{
				public interface IContract
				{
					static IContract() { }
					void Run();
					string Name { get; }
					public int Extra { get; }
					private int Hidden => 1;
				}

				internal interface IHidden { void Run(); }

				public enum Mode { Fast, Slow = 2 }

				public sealed record Pair(int Left, string Right);

				public record Open(int V)
				{
					protected void Hook() { }
					protected class Reach { public int Q { get; } }
					private protected void Own() { }
				}

				public sealed record Closed(int W)
				{
					protected void Never() { }
					protected class Nope { public int Z2 { get; } }
				}

				public readonly record struct Point(int X, int Y);

				public struct Slot { public int Index; }

				public delegate void Handler(int x);

				public static class Extensions { public static int Twice(this int value) => value * 2; }

				public class Box<T>
				{
					public T Value { get; set; }
					protected void Fill() { }
					private protected void Own() { }
					protected internal void Both() { }
					protected class Inner { public int Z { get; } }
				}

				internal class Inside { public int Visible { get; } }
			}

			namespace Outer
			{
				namespace Inner { public class Deep { public int Level { get; } } }
			}

			public class Global { public int A { get; } }

			public partial class Split { public int B { get; } }
			""");
		CSharpSourceFile rest = CSharpSourceFile.Parse("Probe/Split.cs", "public partial class Split { public int C { get; } public void B() { } }\r\n");

		// Act
		IReadOnlyList<string> surface = EngineSeamRules.ExportedSurface([members, shapes, rest]);

		// Assert
		Assert.Equal(
			[
				"Global",
				"Global.A",
				"Outer.Inner.Deep",
				"Outer.Inner.Deep.Level",
				"Probe.Surface.Box`1",
				"Probe.Surface.Box`1.Both",
				"Probe.Surface.Box`1.Fill",
				"Probe.Surface.Box`1.Inner",
				"Probe.Surface.Box`1.Inner.Z",
				"Probe.Surface.Box`1.Value",
				"Probe.Surface.Closed",
				"Probe.Surface.Closed.#ctor",
				"Probe.Surface.Closed.W",
				"Probe.Surface.Extensions",
				"Probe.Surface.Extensions.Twice",
				"Probe.Surface.Handler",
				"Probe.Surface.IContract",
				"Probe.Surface.IContract.Extra",
				"Probe.Surface.IContract.Name",
				"Probe.Surface.IContract.Run",
				"Probe.Surface.Mode",
				"Probe.Surface.Mode.Fast",
				"Probe.Surface.Mode.Slow",
				"Probe.Surface.Open",
				"Probe.Surface.Open.#ctor",
				"Probe.Surface.Open.Hook",
				"Probe.Surface.Open.Reach",
				"Probe.Surface.Open.Reach.Q",
				"Probe.Surface.Open.V",
				"Probe.Surface.Options",
				"Probe.Surface.Options.#ctor",
				"Probe.Surface.Options.Changed",
				"Probe.Surface.Options.Custom",
				"Probe.Surface.Options.First",
				"Probe.Surface.Options.LIMIT",
				"Probe.Surface.Options.Name",
				"Probe.Surface.Options.Nested",
				"Probe.Surface.Options.Nested.Depth",
				"Probe.Surface.Options.Run",
				"Probe.Surface.Options.Second",
				"Probe.Surface.Options.Size",
				"Probe.Surface.Options.implicit operator int",
				"Probe.Surface.Options.operator +",
				"Probe.Surface.Options.this[]",
				"Probe.Surface.Pair",
				"Probe.Surface.Pair.#ctor",
				"Probe.Surface.Pair.Left",
				"Probe.Surface.Pair.Right",
				"Probe.Surface.Point",
				"Probe.Surface.Point.#ctor",
				"Probe.Surface.Point.X",
				"Probe.Surface.Point.Y",
				"Probe.Surface.Slot",
				"Probe.Surface.Slot.Index",
				"Split",
				"Split.B",
				"Split.C",
			],
			surface);
	}

	/// <summary>
	/// Verifies the pinned surface of the step layer of the nettiller product: the options, the verb that registers the built-in steps, the verbs that register the steps and the workflows a package contributes, and the runner, context and options with which
	/// those steps run, and nothing else. A type or a member that becomes public fails this test, so the change has to update the pin on purpose.
	/// </summary>
	[Fact]
	public void WorkflowStepsSurface_ShouldBeThePinnedSurface()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<string> surface = EngineSeamRules.ExportedSurface(Sources(root, STEPS_PROJECT_PATH));

		// Assert
		Assert.Equal(
			[
				"GoldBull.NetTiller.Workflow.Steps.ContributedStepsWorkerBuilderExtensions",
				"GoldBull.NetTiller.Workflow.Steps.ContributedStepsWorkerBuilderExtensions.AddContributedSteps",
				"GoldBull.NetTiller.Workflow.Steps.ContributedWorkflowsWorkerBuilderExtensions",
				"GoldBull.NetTiller.Workflow.Steps.ContributedWorkflowsWorkerBuilderExtensions.AddContributedWorkflows",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepContext",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepContext.Client",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepContext.Runner",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepContext.ServiceKey",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepContext.Services",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunOptions",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunOptions.ChangesDevice",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunOptions.CommitRequested",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunOptions.Timeout",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner.BoundOutput",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner.CreateFailure",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner.ResolveTarget",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner.RunAsync",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner.SafeMessage",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner.Scrub",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.AllowRequestConnectionOverride",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.ConfigHashKey",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxBatchOutputLength",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxCommandsPerRequest",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxConfigLength",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxInlineTransferBytes",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxOutputLength",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxParsedLength",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxParsedRecords",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.StepTimeout",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerWorkflowStepsWorkerBuilderExtensions",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerWorkflowStepsWorkerBuilderExtensions.AddNetTillerSteps",
			],
			surface);
	}

	/// <summary>
	/// Verifies the pinned surface of the activity layer of the nettiller product: the options, the registration verb, and the types with which a package contributes its own activities and orchestrations, and nothing else.
	/// </summary>
	[Fact]
	public void DurableTaskActivitiesSurface_ShouldBeThePinnedSurface()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<string> surface = EngineSeamRules.ExportedSurface(Sources(root, ACTIVITIES_PROJECT_PATH));

		// Assert
		Assert.Equal(
			[
				"GoldBull.NetTiller.DTFx.Activities.ContributedActivitiesDurableTaskWorkerBuilderExtensions",
				"GoldBull.NetTiller.DTFx.Activities.ContributedActivitiesDurableTaskWorkerBuilderExtensions.AddContributedActivities",
				"GoldBull.NetTiller.DTFx.Activities.ContributedActivitiesDurableTaskWorkerBuilderExtensions.AddContributedOrchestrations",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityContext",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityContext.Client",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityContext.Runner",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityContext.ServiceKey",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityContext.Services",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunOptions",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunOptions.ChangesDevice",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunOptions.CommitRequested",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunOptions.Timeout",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner.BoundOutput",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner.CreateFailure",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner.ResolveTarget",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner.RunAsync",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner.SafeMessage",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner.Scrub",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.ActivityTimeout",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.AllowRequestConnectionOverride",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.ConfigHashKey",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxBatchOutputLength",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxCommandsPerRequest",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxConfigLength",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxInlineTransferBytes",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxOutputLength",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxParsedLength",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxParsedRecords",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerDTFxActivitiesDurableTaskWorkerBuilderExtensions",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerDTFxActivitiesDurableTaskWorkerBuilderExtensions.AddNetTillerActivities",
			],
			surface);
	}

	/// <summary>
	/// Verifies the pinned surface of the contribution types that the core adds to its <c>Features</c> namespace: the name policy, the registration and the kind of a contribution. What only the core needs (the registry of the registrations
	/// and its helpers) stays internal.
	/// </summary>
	[Fact]
	public void ContributionTypesSurface_ShouldBeThePinnedSurface()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<string> surface = EngineSeamRules.ExportedSurface([.. ContributionFiles.Select(path => CSharpSourceFile.Load(root, path))]);

		// Assert
		Assert.Equal(
			[
				"GoldBull.NetTiller.Core.Features.ContributedNames",
				"GoldBull.NetTiller.Core.Features.ContributedNames.FinalName",
				"GoldBull.NetTiller.Core.Features.ContributedNames.IsReservedPack",
				"GoldBull.NetTiller.Core.Features.ContributedNames.OperationFor",
				"GoldBull.NetTiller.Core.Features.ContributedNames.Validate",
				"GoldBull.NetTiller.Core.Features.ContributionKind",
				"GoldBull.NetTiller.Core.Features.ContributionKind.Activity",
				"GoldBull.NetTiller.Core.Features.ContributionKind.Orchestration",
				"GoldBull.NetTiller.Core.Features.ContributionKind.Step",
				"GoldBull.NetTiller.Core.Features.ContributionKind.Workflow",
				"GoldBull.NetTiller.Core.Features.Contributions",
				"GoldBull.NetTiller.Core.Features.Contributions.TryRegister",
			],
			surface);
	}

	#endregion
}
