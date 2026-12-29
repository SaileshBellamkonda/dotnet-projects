// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// The part of a webhook delivery that the intake reads. The input of the workflow is a
/// <see cref="WorkflowWebhookEvent"/>, whose other members are not needed.
/// </summary>
/// <param name="Hook">The hook the delivery arrived on.</param>
/// <param name="Body">The body of the delivery.</param>
internal sealed record IntakeInputV1(string Hook, JsonNode? Body) : BaseInput;
