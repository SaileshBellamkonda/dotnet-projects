// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>What a store keeps of a dashboard besides its identity.</summary>
/// <param name="Name">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Definition">The definition as JSON.</param>
/// <param name="SchemaVersion">The format version of the definition.</param>
public sealed record DashboardContent(string Name, string Description, string Definition, int SchemaVersion);
