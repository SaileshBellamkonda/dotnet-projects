// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>The body of an answer that refuses a request.</summary>
/// <param name="Message">What is wrong.</param>
/// <param name="Errors">The parts that are wrong. GitHub sends objects and, for some requests, strings.</param>
internal sealed record GitHubErrorReply(string? Message, JsonElement Errors);

/// <summary>The source generated JSON of the GitHub steps.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(GitHubErrorReply))]
internal sealed partial class GitHubJsonContext : JsonSerializerContext;
