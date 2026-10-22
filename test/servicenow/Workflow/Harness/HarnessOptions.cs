// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Harness;

/// <summary>
/// Configures a <see cref="TicketDedupWorkflowHarness"/>.
/// </summary>
internal sealed class HarnessOptions
{
	/// <summary>
	/// Gets the service keys of the ITSM instances to fake next to the default one (the one a run without a service key uses).
	/// </summary>
	/// <value>The keys; a fake client is registered for each, under that key.</value>
	public List<string> ServiceKeys { get; } = [];

	/// <summary>
	/// Gets or sets a callback that adds services, for example the fake steps of a derived workflow.
	/// </summary>
	/// <value>The callback, or <see langword="null"/> for none.</value>
	public Action<IServiceCollection>? ConfigureServices { get; set; }

	/// <summary>
	/// Gets or sets a callback that registers more workflows and steps on the worker, after the default workflow.
	/// </summary>
	/// <value>The callback, or <see langword="null"/> for none.</value>
	public Action<IWorkflowWorkerBuilder>? ConfigureWorker { get; set; }

	/// <summary>
	/// Gets or sets how many turns one execution generation may take before the harness gives up.
	/// </summary>
	/// <value>A thousand turns by default.</value>
	/// <remarks>
	/// A turn budget, not a wall-clock one: nothing here runs on real time (timers jump the harness's virtual clock straight to their fire instant), so a stuck workflow is a logic bug, an
	/// unbounded retry loop most commonly, rather than something a longer timeout would ever resolve.
	/// </remarks>
	public int MaxTurnsPerGeneration { get; set; } = 1_000;
}
