// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>T1: configuration mode of the <c>huawei_vrpv8</c> driver over real SSH.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers a test class through its public visibility, and this class only inherits its tests.")]
public sealed class HuaweiVrpv8ConfigTests() : CommitConfigFamilyTests("huawei_vrpv8");
