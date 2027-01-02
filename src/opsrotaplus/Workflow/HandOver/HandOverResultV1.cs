// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;

namespace GoldBull.OpsRotaPlus.Workflow.HandOver;

/// <summary>What a hand-over notice did.</summary>
/// <param name="Told">How many people a confirmed send reached.</param>
internal sealed record HandOverResultV1(int Told) : BaseResult;
