// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using GoldBull.NetTiller.Workflow.Workflows;

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Provides the extension that registers the NetTiller workflows with a Workflow worker.
/// </summary>
/// <remarks>
/// The workflows reference the NetTiller steps only through their interfaces
/// (<see cref="INetTillerCommandSteps"/> and <see cref="INetTillerConfigSteps"/>). Register an implementation of
/// those steps on the same worker, for example with <c>AddNetTillerSteps</c> from <c>NetTiller.Workflow.Steps</c>, once
/// per credential domain (service key) that a <see cref="DeviceTargetV2.ServiceKey"/> can name.
/// </remarks>
public static class NetTillerWorkflowWorkerBuilderExtensions
{
	private static readonly ConditionalWeakTable<IWorkflowWorkerBuilder, MarkedBuilder> _registered = new();

	private static readonly Type[] _workflowTypes =
	[
		typeof(DeviceWaitUntilReachableWorkflow),
		typeof(DeviceRunCommandsWorkflow),
		typeof(FleetRunCommandsWorkflow),
		typeof(ConfigBackupWorkflow),
		typeof(FleetBackupWorkflow),
		typeof(FleetScheduledBackupWorkflow),
		typeof(ConfigPushWorkflow),
		typeof(FleetPushWorkflow),
		typeof(PortDownWorkflow),
	];

	/// <summary>
	/// Registers every NetTiller workflow (device wait, device and fleet command runs, configuration and fleet
	/// backup, scheduled backup, configuration and fleet push, and port-down diagnosis and remediation) with the worker.
	/// </summary>
	/// <param name="builder">The worker builder.</param>
	/// <returns>The same builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The workflows are registered once for each worker builder: a repeat of the call on the same builder registers nothing, because the engine refuses a name and version that is registered twice when the worker is built.
	/// The builder is marked only after every workflow was registered. A call that throws before it registered anything leaves no mark, so a later call registers all of them; after a throw part way through, the workflows registered so far stay on the builder and a retry is not promised, because it would register them a second time. Another worker builder (another worker key) registers its own workflows.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddNetTillerWorkflows(this IWorkflowWorkerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		MarkedBuilder mark = _registered.GetOrCreateValue(builder);
		lock (mark)
		{
			if (mark.Registered)
			{
				return builder;
			}

			foreach (Type workflowType in _workflowTypes)
			{
				builder.AddAnnotatedWorkflowsFrom(workflowType);
			}

			mark.Registered = true;
		}

		return builder;
	}

	// The mark of a worker builder whose workflows this verb registered. The engine keeps its catalog of workflows in the builder, so the mark lives with the builder, and it is written after the registration, so a call that threw before it registered anything leaves none; a call that threw part way keeps what it registered.
	private sealed class MarkedBuilder
	{
		public bool Registered { get; set; }
	}
}
