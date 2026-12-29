// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>The body of an answer that refuses a request.</summary>
/// <param name="Message">What is wrong: a text, a list of texts, or per member of the input what is wrong with it.</param>
/// <param name="Error">What is wrong, for a request that GitLab does not take or a token without the right scope.</param>
/// <param name="ErrorDescription">More about <paramref name="Error"/>.</param>
internal sealed record GitLabErrorReply(JsonElement Message, JsonElement Error, JsonElement ErrorDescription);

/// <summary>The source generated JSON of the GitLab steps.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(GitLabErrorReply))]
[JsonSerializable(typeof(GitLabUserReply))]
[JsonSerializable(typeof(GitLabIssueReply))]
[JsonSerializable(typeof(List<GitLabIssueReply>))]
[JsonSerializable(typeof(GitLabNoteReply))]
[JsonSerializable(typeof(List<GitLabNoteReply>))]
[JsonSerializable(typeof(GitLabNewIssue))]
[JsonSerializable(typeof(GitLabIssueChange))]
[JsonSerializable(typeof(GitLabNewNote))]
[JsonSerializable(typeof(GitLabMergeReply))]
[JsonSerializable(typeof(List<GitLabMergeReply>))]
[JsonSerializable(typeof(GitLabNewMerge))]
[JsonSerializable(typeof(GitLabFileReply))]
[JsonSerializable(typeof(GitLabNewCommit))]
[JsonSerializable(typeof(GitLabCommitReply))]
[JsonSerializable(typeof(GitLabNewPipeline))]
[JsonSerializable(typeof(GitLabPipelineReply))]
internal sealed partial class GitLabJsonContext : JsonSerializerContext;
