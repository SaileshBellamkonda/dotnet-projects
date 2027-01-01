// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>A starter dashboard that a data source offers. It is treated like any imported definition.</summary>
/// <param name="Id">The identifier of the template.</param>
/// <param name="Title">The name shown to users.</param>
/// <param name="Definition">The dashboard definition as JSON.</param>
public sealed record DataTemplate(string Id, string Title, string Definition);
