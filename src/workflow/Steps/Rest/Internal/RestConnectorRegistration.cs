// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>A built-in connector of one worker builder.</summary>
/// <param name="Builder">The builder it was added to; two keyed workers can each have the same connector.</param>
/// <param name="Definition">The checked definition.</param>
/// <param name="Sha256">The SHA-256 of its document, in lower case hexadecimal.</param>
internal sealed record RestConnectorRegistration(IWorkflowWorkerBuilder Builder, RestConnectorDefinition Definition, string Sha256);
