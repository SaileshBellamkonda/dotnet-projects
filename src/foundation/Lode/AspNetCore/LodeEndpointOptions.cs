// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// Endpoint metadata that changes the options for one endpoint.
/// </summary>
/// <param name="Configure">What changes a copy of the options of the application.</param>
internal sealed record LodeEndpointOptions(Action<LodeAspNetCoreOptions> Configure);
