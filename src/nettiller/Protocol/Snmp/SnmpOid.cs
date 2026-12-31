// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>An object identifier, in dotted text such as <c>1.3.6.1.2.1.1.3.0</c>.</summary>
/// <param name="Value">The dotted text.</param>
public sealed record SnmpOid(string Value);
