// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>One error of a GraphQL answer. The secrets of the connection are replaced with <c>[redacted]</c>.</summary>
/// <param name="Message">What the service says went wrong, or an empty text when the error has no message.</param>
/// <param name="Path">The field of the result that the error belongs to, when the service names one.</param>
/// <param name="Extensions">What the service adds to the error, such as a code.</param>
public sealed record HttpGraphQLErrorV1(string Message, JsonNode? Path = null, JsonNode? Extensions = null);
