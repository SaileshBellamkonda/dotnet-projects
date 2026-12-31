// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>The value of a variable, in text form.</summary>
/// <param name="Text">The text of the value.</param>
public sealed record SnmpValue(string Text);
