// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>A dashboard as a list shows it, for one user.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The title, shown as text.</param>
/// <param name="Description">The description, shown as text.</param>
/// <param name="Version">The version, which an update has to name.</param>
/// <param name="IsOwner">Whether the user owns it.</param>
/// <param name="Permission">What the user may do.</param>
/// <param name="IsFavorite">Whether the user marked it a favourite.</param>
/// <param name="IsDefault">Whether it is the default of the user.</param>
/// <param name="UpdatedAt">When it was last saved.</param>
/// <param name="UpdatedBy">Who last saved it; empty for a user who cannot edit the dashboard.</param>
public sealed record DashboardSummary(Guid Id, string Name, string Description, long Version, bool IsOwner, DashboardPermission Permission, bool IsFavorite, bool IsDefault, DateTimeOffset UpdatedAt, string UpdatedBy);
