// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>The body of a request: exactly one of text, JSON, a form or the parts of a multipart body.</summary>
/// <param name="Text">A text body, sent as UTF-8.</param>
/// <param name="Json">A JSON body.</param>
/// <param name="ContentType">
/// The content type of <paramref name="Text"/> or <paramref name="Json"/>; <c>text/plain; charset=utf-8</c> and <c>application/json</c> by default.
/// </param>
/// <param name="Form">The fields of an <c>application/x-www-form-urlencoded</c> body.</param>
/// <param name="Parts">The parts of a <c>multipart/form-data</c> body.</param>
public sealed record HttpBodyV1(
	string? Text = null,
	JsonNode? Json = null,
	string? ContentType = null,
	IReadOnlyDictionary<string, string>? Form = null,
	IReadOnlyList<HttpPartV1>? Parts = null);
