// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Command;
using DurableTask.Core.History;

using LLL.DurableTask.EFCore;

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.DTFx.Harness;

/// <summary>
/// Options for <see cref="NetTillerOrchestrationHarness"/>.
/// </summary>
internal sealed class HarnessOptions
{
	/// <summary>Gets the credential domains (service keys) to register fake activities for, besides the default one.</summary>
	public List<string> Domains { get; } = [];

	/// <summary>Gets or sets the orchestration types to register instead of every NetTiller orchestration.</summary>
	public Type[]? OrchestrationTypes { get; set; }

	/// <summary>Gets or sets registrations made after those of the harness, so that its hosted services start after the engine and the worker.</summary>
	public Action<IServiceCollection>? ConfigureServices { get; set; }

	/// <summary>Gets or sets whether a finished run's history is replayed offline and compared with the live result.</summary>
	public bool ReplayAfterRun { get; set; } = true;

	/// <summary>Gets or sets how long a run may take before the harness gives up.</summary>
	public TimeSpan RunTimeout { get; set; } = TimeSpan.FromSeconds(60);
}
