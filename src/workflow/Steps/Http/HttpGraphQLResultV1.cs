// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>The answer of a GraphQL operation. The secrets of the connection are replaced with <c>[redacted]</c>.</summary>
/// <param name="StatusCode">The HTTP status.</param>
/// <param name="Headers">The headers of the answer, without the ones that carry credentials or cookies; several values are joined with a comma.</param>
/// <param name="Data">The <c>data</c> member of the answer, or <see langword="null"/> when the service sent none.</param>
/// <param name="Errors">
/// The errors of the answer. Empty unless <see cref="HttpGraphQLRequestV1.AllowErrors"/> is set, since errors fail the step otherwise. An answer with
/// more than 1,000 errors fails the step also then.
/// </param>
public sealed record HttpGraphQLResultV1(
	int StatusCode,
	IReadOnlyDictionary<string, string> Headers,
	JsonNode? Data,
	IReadOnlyList<HttpGraphQLErrorV1> Errors);
