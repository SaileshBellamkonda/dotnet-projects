// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>How a user stands to a dashboard.</summary>
/// <param name="IsOwner">Whether the user owns it.</param>
/// <param name="SharedPermission">The widest permission a share gives the user, or <see langword="null"/> for none.</param>
public sealed record DashboardAccess(bool IsOwner, DashboardPermission? SharedPermission);
