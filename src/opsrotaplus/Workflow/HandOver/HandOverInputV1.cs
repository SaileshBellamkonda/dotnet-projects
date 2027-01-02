// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;

namespace GoldBull.OpsRotaPlus.Workflow.HandOver;

/// <summary>The input of a hand-over notice. It holds identifiers only, so that history records nothing else.</summary>
/// <param name="OverrideId">The override.</param>
/// <param name="RecipientIds">The people to tell.</param>
/// <param name="Cancelled">Whether the override was cancelled.</param>
internal sealed record HandOverInputV1(Guid OverrideId, IReadOnlyList<Guid> RecipientIds, bool Cancelled) : BaseInput;
