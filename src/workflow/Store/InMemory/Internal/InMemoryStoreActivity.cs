// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>What the hub of a store has to do at one instant.</summary>
/// <param name="IsBusy">Whether work is leased, held back after it was given up, or can be claimed now.</param>
/// <param name="NextDueAt">
/// The earliest later time, in UTC, at which a workflow, an entity or a step comes due, or <see langword="null"/> when
/// none waits for one. Work that is leased or held back is left out.
/// </param>
/// <param name="NextScheduleAt">
/// The earliest later time, in UTC, at which a schedule comes due, or <see langword="null"/> when there is none or
/// schedules were not asked for. It is apart from <paramref name="NextDueAt"/> because an enabled schedule always has one.
/// </param>
internal readonly record struct InMemoryStoreActivity(bool IsBusy, DateTime? NextDueAt, DateTime? NextScheduleAt);
