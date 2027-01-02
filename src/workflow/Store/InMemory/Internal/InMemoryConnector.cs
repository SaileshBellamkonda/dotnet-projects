// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>One published connector version of a hub, with what it counts against the limits.</summary>
/// <param name="Published">The version with its document.</param>
/// <param name="StepCount">The steps the version adds to a worker's catalogue.</param>
/// <param name="SchemaBytes">The UTF-8 bytes of the schemas of those steps.</param>
internal sealed record InMemoryConnector(WorkflowConnectorVersion Published, int StepCount, int SchemaBytes);
