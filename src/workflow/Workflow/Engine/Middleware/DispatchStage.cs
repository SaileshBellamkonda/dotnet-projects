// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Middleware;

/// <summary>A function that runs one stage of a <see cref="DispatchPipeline"/> run.</summary>
/// <param name="context">The shared context for this dispatch pipeline run.</param>
/// <returns>A task that completes once this stage finishes.</returns>
/// <remarks>
/// Named <c>DispatchStage</c>, not <c>DispatchDelegate</c>: CA1711 reserves the "Delegate" suffix.
/// </remarks>
public delegate Task DispatchStage(DispatchContext context);
