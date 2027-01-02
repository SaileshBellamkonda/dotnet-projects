// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>A part of a data source that the user picks, such as a task hub.</summary>
/// <param name="Id">The identifier that a query carries.</param>
/// <param name="DisplayName">The name shown to users.</param>
public sealed record DataScope(string Id, string DisplayName);
