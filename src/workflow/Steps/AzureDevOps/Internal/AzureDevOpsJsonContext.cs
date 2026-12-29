// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>What Azure DevOps says about a request that it refuses.</summary>
/// <param name="Message">What is wrong, mostly a text that starts with a code such as <c>TF401232</c>.</param>
internal sealed record AzureDevOpsErrorReply(JsonElement Message);

/// <summary>One page of a list.</summary>
/// <typeparam name="TItem">The type of an item.</typeparam>
/// <param name="Value">The items.</param>
internal sealed record AzureDevOpsList<TItem>(List<TItem>? Value);

/// <summary>One operation of a JSON patch document, which creates and changes a work item.</summary>
/// <param name="Op">What is done, such as <c>add</c> or <c>test</c>.</param>
/// <param name="Path">What it is done to, such as <c>/fields/System.Title</c>.</param>
/// <param name="Value">The value.</param>
internal sealed record AzureDevOpsPatchOperation(string Op, string Path, JsonElement Value);

/// <summary>The JSON of what the steps send and read.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AzureDevOpsErrorReply))]
[JsonSerializable(typeof(IReadOnlyList<AzureDevOpsPatchOperation>))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(AzureDevOpsConnectionDataReply))]
[JsonSerializable(typeof(AzureDevOpsWorkItemReply))]
[JsonSerializable(typeof(AzureDevOpsList<AzureDevOpsWorkItemReply>))]
[JsonSerializable(typeof(AzureDevOpsWiqlQuery))]
[JsonSerializable(typeof(AzureDevOpsWiqlReply))]
[JsonSerializable(typeof(AzureDevOpsNewComment))]
[JsonSerializable(typeof(AzureDevOpsCommentReply))]
[JsonSerializable(typeof(AzureDevOpsCommentList))]
[JsonSerializable(typeof(AzureDevOpsPullRequestReply))]
[JsonSerializable(typeof(AzureDevOpsList<AzureDevOpsPullRequestReply>))]
[JsonSerializable(typeof(AzureDevOpsNewPullRequest))]
[JsonSerializable(typeof(AzureDevOpsNewThread))]
[JsonSerializable(typeof(AzureDevOpsThreadReply))]
[JsonSerializable(typeof(AzureDevOpsList<AzureDevOpsThreadReply>))]
[JsonSerializable(typeof(AzureDevOpsItemReply))]
[JsonSerializable(typeof(AzureDevOpsList<AzureDevOpsRefReply>))]
[JsonSerializable(typeof(AzureDevOpsNewPush))]
[JsonSerializable(typeof(AzureDevOpsPushReply))]
[JsonSerializable(typeof(AzureDevOpsNewRun))]
[JsonSerializable(typeof(AzureDevOpsRunReply))]
internal sealed partial class AzureDevOpsJsonContext : JsonSerializerContext;
