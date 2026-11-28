// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Agent.DTFx.General;

/// <summary>
/// An orchestration that finishes at once, so a test can put completed instances into the store for the cleanup orchestration to find.
/// </summary>
/// <remarks>
/// The in-memory store cannot be back-dated, so the tests do not age these instances: they decide which ones the cleanup may purge by the cursor they start it with.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the Durable Task worker when it registers the annotated orchestration.")]
[Orchestration(Name = nameof(SeedOrchestration), Version = "V1")]
internal sealed class SeedOrchestration : OrchestrationBase<SeedOrchestrationInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override Task<EmptyResult> ExecuteAsync(EOrchestrationContext context, SeedOrchestrationInput input) => Task.FromResult(new EmptyResult());
}
