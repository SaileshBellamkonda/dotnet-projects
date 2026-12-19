// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// What a redactor knows about the payload that it redacts.
/// </summary>
/// <param name="Protocol">The key of the protocol of the endpoint.</param>
/// <param name="OperationName">The name of the operation.</param>
/// <param name="IsRequest"><see langword="true"/> for what is sent to the device, <see langword="false"/> for what it answered.</param>
[Experimental("GBNP0003", Message = "Payload redaction is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed record PayloadRedactionContext(string Protocol, string OperationName, bool IsRequest);
