// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// What the intake compares of one member of a delivery, taken before the alert data is trimmed.
/// </summary>
/// <param name="Fingerprint">The sender's identity of the member, or <see langword="null"/> when it sent none.</param>
/// <param name="StartsAt">When the problem started by the sender's clock, or <see langword="null"/>.</param>
/// <param name="EndsAt">When the problem ended by the sender's clock, or <see langword="null"/>.</param>
/// <param name="Firing">Whether the member still fires.</param>
public sealed record IntakeMemberV1(string? Fingerprint, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, bool Firing);
