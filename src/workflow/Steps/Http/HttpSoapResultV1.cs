// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Http;

/// <summary>The answer of a SOAP call. The secrets of the connection are replaced with <c>[redacted]</c>.</summary>
/// <param name="StatusCode">The HTTP status.</param>
/// <param name="Headers">The headers of the answer, without the ones that carry credentials or cookies; several values are joined with a comma.</param>
/// <param name="Body">
/// The XML elements inside the SOAP body, or <see langword="null"/> when the body is empty, holds a fault or the answer is no SOAP envelope.
/// </param>
/// <param name="Fault">The fault of the answer. Only set when <see cref="HttpSoapRequestV1.FailOnError"/> is <see langword="false"/>.</param>
public sealed record HttpSoapResultV1(
	int StatusCode,
	IReadOnlyDictionary<string, string> Headers,
	string? Body = null,
	HttpSoapFaultV1? Fault = null);
