// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>One person to tell about an override.</summary>
/// <param name="OverrideId">The override.</param>
/// <param name="UserId">The person to tell.</param>
/// <param name="Cancelled">Whether the override was cancelled, rather than added.</param>
public sealed record NotifyHandOverRequestV1(Guid OverrideId, Guid UserId, bool Cancelled);
