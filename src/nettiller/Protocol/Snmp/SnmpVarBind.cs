// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>A variable binding: an object identifier and its value.</summary>
/// <param name="Oid">The object identifier.</param>
/// <param name="Value">The value, or <see langword="null"/> when the binding carries none, as in a request to read.</param>
public sealed record SnmpVarBind(SnmpOid Oid, SnmpValue? Value = null);
