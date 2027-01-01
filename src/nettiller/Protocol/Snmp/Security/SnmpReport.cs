// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>What a Report says (RFC 3412 section 7.1 step 3).</summary>
/// <remarks>An unauthenticated Report can be forged, so it is acted on only for the request whose message identifier it carries.</remarks>
/// <param name="Counter">The name of the error counter, which is that of the first binding.</param>
internal sealed record SnmpReport(SnmpOid Counter);
