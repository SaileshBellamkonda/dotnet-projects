// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Http;

/// <summary>A SOAP fault. The secrets of the connection are replaced with <c>[redacted]</c>.</summary>
/// <param name="Code">The fault code as the service wrote it, such as <c>soap:Server</c>.</param>
/// <param name="Reason">What the service says went wrong.</param>
/// <param name="Role">The actor (SOAP 1.1) or role (SOAP 1.2) that raised the fault, when the service names one.</param>
/// <param name="Detail">The XML inside the detail element, or <see langword="null"/> when there is none.</param>
public sealed record HttpSoapFaultV1(string Code, string Reason, string? Role = null, string? Detail = null);
