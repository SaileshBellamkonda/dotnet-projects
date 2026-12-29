// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The input of the step that reads a delivery.
/// </summary>
/// <param name="Hook">The hook the delivery arrived on, which names its source settings.</param>
/// <param name="Body">The body of the delivery as received.</param>
public sealed record ParseAlertRequestV1(string Hook, JsonNode? Body);
