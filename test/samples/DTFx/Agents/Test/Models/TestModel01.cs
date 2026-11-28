// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Agent.DTFx.Test.Models;

/// <summary>
/// Test data model for DTFx activity testing.
/// </summary>
/// <param name="ServiceName">The service name.</param>
/// <param name="Start">The test start time.</param>
/// <param name="Flags">The test behavior flags.</param>
internal sealed record TestModel01(string ServiceName, DateTime Start, TestFlags Flags) : BaseInput;
