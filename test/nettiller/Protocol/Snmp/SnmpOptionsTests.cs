// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>
/// Tests of the defaults of the options.
/// </summary>
public sealed class SnmpOptionsTests
{
	/// <summary>
	/// Verifies that a device with nothing configured is spoken to with SNMPv3, the only version that authenticates and encrypts.
	/// </summary>
	[Fact]
	public void DefaultVersion_IsVersion3() => Assert.Equal(SnmpVersion.V3, new SnmpOptions().DefaultVersion);
}
