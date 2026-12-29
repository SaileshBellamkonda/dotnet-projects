// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>The body of an answer that refuses a request.</summary>
/// <param name="Message">What is wrong.</param>
/// <param name="Errors">The parts that are wrong. GitHub sends objects and, for some requests, strings.</param>
internal sealed record GitHubErrorReply(string? Message, JsonElement Errors);

/// <summary>The answer that gives the token of an installation of a GitHub App.</summary>
/// <param name="Token">The token.</param>
/// <param name="ExpiresAt">When the token expires.</param>
/// <remarks>Read only, and its text form is never written: the generated one would print the token.</remarks>
internal sealed record GitHubInstallationToken(string? Token, DateTimeOffset? ExpiresAt)
{
	/// <inheritdoc />
	public override string ToString() => nameof(GitHubInstallationToken);
}

/// <summary>The source generated JSON of the GitHub steps.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(GitHubErrorReply))]
[JsonSerializable(typeof(GitHubInstallationToken))]
[JsonSerializable(typeof(GitHubUserReply))]
[JsonSerializable(typeof(GitHubAppReply))]
[JsonSerializable(typeof(GitHubIssueReply))]
[JsonSerializable(typeof(List<GitHubIssueReply>))]
[JsonSerializable(typeof(GitHubCommentReply))]
[JsonSerializable(typeof(List<GitHubCommentReply>))]
[JsonSerializable(typeof(GitHubNewIssue))]
[JsonSerializable(typeof(GitHubIssueChange))]
[JsonSerializable(typeof(GitHubNewComment))]
[JsonSerializable(typeof(GitHubPullReply))]
[JsonSerializable(typeof(List<GitHubPullReply>))]
[JsonSerializable(typeof(GitHubNewPull))]
[JsonSerializable(typeof(JsonNode))]
[JsonSerializable(typeof(GitHubContentReply))]
[JsonSerializable(typeof(GitHubNewContent))]
[JsonSerializable(typeof(GitHubWrittenReply))]
[JsonSerializable(typeof(GitHubNewDispatch))]
[JsonSerializable(typeof(GitHubDispatchReply))]
[JsonSerializable(typeof(GitHubRunReply))]
internal sealed partial class GitHubJsonContext : JsonSerializerContext;
