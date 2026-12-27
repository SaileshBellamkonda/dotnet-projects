// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The result of paging the fallback group.
/// </summary>
/// <param name="Notified">How many pages were sent by this call or had been sent before.</param>
public sealed record NotifyFallbackResultV1(int Notified);
