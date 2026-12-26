// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>The answer of a request. The secrets of the connection are replaced with <c>[redacted]</c>.</summary>
/// <param name="StatusCode">The HTTP status.</param>
/// <param name="Headers">The headers of the answer, without the ones that carry credentials or cookies; several values are joined with a comma.</param>
/// <param name="Text">The body as text, or <see langword="null"/> when the body is empty or read as JSON.</param>
/// <param name="Json">The body of a JSON answer, or <see langword="null"/> when the answer is not JSON.</param>
/// <param name="ContentType">The content type of the answer.</param>
public sealed record HttpResultV1(
	int StatusCode,
	IReadOnlyDictionary<string, string> Headers,
	string? Text = null,
	JsonNode? Json = null,
	string? ContentType = null);
