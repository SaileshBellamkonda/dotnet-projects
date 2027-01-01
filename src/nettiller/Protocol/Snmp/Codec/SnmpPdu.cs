// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>A PDU (RFC 3416 section 3).</summary>
/// <param name="Type">The type.</param>
/// <param name="RequestId">The request identifier.</param>
/// <param name="ErrorStatus">The error status, or the non-repeaters of a GetBulk.</param>
/// <param name="ErrorIndex">The error index, or the max-repetitions of a GetBulk.</param>
/// <param name="VarBinds">The variable bindings.</param>
internal sealed record SnmpPdu(SnmpPduType Type, int RequestId, int ErrorStatus, int ErrorIndex, IReadOnlyList<SnmpVarBind> VarBinds);
