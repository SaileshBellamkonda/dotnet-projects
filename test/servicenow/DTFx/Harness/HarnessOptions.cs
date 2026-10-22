// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx.Harness;

/// <summary>
/// Configures a <see cref="TicketDedupOrchestrationHarness"/>.
/// </summary>
internal sealed class HarnessOptions
{
	/// <summary>
	/// Gets the service keys of the ITSM instances to fake next to the default one (the one a run without a service key uses).
	/// </summary>
	/// <value>The keys; a fake client is registered for each, under that key.</value>
	public List<string> ServiceKeys { get; } = [];

	/// <summary>
	/// Gets or sets a callback that adds services, for example the fake activities of a derived orchestration.
	/// </summary>
	/// <value>The callback, or <see langword="null"/> for none.</value>
	public Action<IServiceCollection>? ConfigureServices { get; set; }

	/// <summary>
	/// Gets or sets a callback that registers more orchestrations and activities on the worker, after the default orchestration.
	/// </summary>
	/// <value>The callback, or <see langword="null"/> for none.</value>
	public Action<IDurableTaskWorkerBuilder>? ConfigureWorker { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether each finished history is replayed offline to prove the body deterministic.
	/// </summary>
	/// <value><see langword="true"/> by default.</value>
	public bool ReplayAfterRun { get; set; } = true;

	/// <summary>
	/// Gets or sets how long a run may take before the harness gives up.
	/// </summary>
	/// <value>A minute by default.</value>
	public TimeSpan RunTimeout { get; set; } = TimeSpan.FromSeconds(60);
}
