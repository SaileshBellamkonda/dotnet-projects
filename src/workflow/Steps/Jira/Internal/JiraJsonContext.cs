// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>What Jira says about a request that it refuses, in whichever of its shapes.</summary>
/// <param name="ErrorMessages">The messages of the platform API.</param>
/// <param name="Errors">What is wrong with which field, in the platform API.</param>
/// <param name="ErrorMessage">The message of the service management API.</param>
/// <param name="Message">The message of the gateway of <c>api.atlassian.com</c>.</param>
internal sealed record JiraErrorReply(JsonElement ErrorMessages, JsonElement Errors, JsonElement ErrorMessage, JsonElement Message);

/// <summary>The JSON of what the steps send and read.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(JiraErrorReply))]
[JsonSerializable(typeof(JiraNode))]
[JsonSerializable(typeof(JiraUserReply))]
[JsonSerializable(typeof(JiraIssueReply))]
[JsonSerializable(typeof(JiraSearchReply))]
[JsonSerializable(typeof(JiraIssueWrite))]
[JsonSerializable(typeof(JiraCommentReply))]
[JsonSerializable(typeof(JiraCommentPage))]
[JsonSerializable(typeof(JiraCommentIds))]
[JsonSerializable(typeof(JiraCommentList))]
[JsonSerializable(typeof(JiraNewComment))]
[JsonSerializable(typeof(JiraTransitionList))]
[JsonSerializable(typeof(JiraTransitionWrite))]
[JsonSerializable(typeof(JiraTransitionRef))]
[JsonSerializable(typeof(JiraNewRequest))]
[JsonSerializable(typeof(JiraRequestReply))]
[JsonSerializable(typeof(JiraRequestTypeFields))]
[JsonSerializable(typeof(JiraNewRequestComment))]
[JsonSerializable(typeof(JiraRequestCommentReply))]
[JsonSerializable(typeof(JiraTransitionPage))]
[JsonSerializable(typeof(JiraEmptyReply))]
[JsonSerializable(typeof(string))]
internal sealed partial class JiraJsonContext : JsonSerializerContext;
