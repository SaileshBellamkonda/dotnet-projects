// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using GoldBull.Workflow.Steps.AzureDevOps.Internal;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The members of a pull request that the client tests read.</summary>
internal sealed record PullRequestReply(long PullRequestId, string? Status, string? Title);

/// <summary>The body of a request that creates a pull request.</summary>
internal sealed record PullRequestBody(string Title);

/// <summary>The JSON of the types that the client tests send and read, named as Azure DevOps names its members.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PullRequestReply))]
[JsonSerializable(typeof(AzureDevOpsList<PullRequestReply>))]
[JsonSerializable(typeof(PullRequestBody))]
[JsonSerializable(typeof(int))]
internal sealed partial class TestJsonContext : JsonSerializerContext;

/// <summary>
/// Answers as the Azure DevOps REST API documentation shows them for a pull request, a list of pull requests and the refusals, cut to the members
/// that matter here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class AzureDevOpsReplies
{
	public const string PULL_REQUEST = """{"pullRequestId":22,"codeReviewId":22,"status":"active","title":"Found a bug","isDraft":false}""";

	public const string NOT_FOUND =
		"""{"$id":"1","innerException":null,"message":"TF401180: The requested pull request was not found.","typeKey":"GitPullRequestNotFoundException","errorCode":0,"eventId":3000}""";

	public const string FORBIDDEN =
		"""{"$id":"1","message":"TF401027: You need the Git 'PullRequestContribute' permission to perform this action.","typeKey":"GitNeedsPermissionException"}""";

	public const string LIMIT =
		"""{"$id":"1","message":"TF400733: The request has been canceled: Request was blocked due to exceeding usage of resource in namespace."}""";

	/// <summary>What Azure DevOps answers, with status 203, to a credential that it does not take.</summary>
	public const string SIGN_IN_PAGE = "<!DOCTYPE html><html><head><title>Azure DevOps Services | Sign In</title></head><body>Sign in</body></html>";

	public static JsonTypeInfo<PullRequestReply> PullRequest => TestJsonContext.Default.PullRequestReply;

	public static JsonTypeInfo<AzureDevOpsList<PullRequestReply>> PullRequests => TestJsonContext.Default.AzureDevOpsListPullRequestReply;

	public static JsonTypeInfo<PullRequestBody> NewPullRequest => TestJsonContext.Default.PullRequestBody;

	/// <summary>A page of pull requests with the ids from <paramref name="first"/> on.</summary>
	public static string Page(int first, int count)
		=> """{"value":[""" + string.Join(',', Enumerable.Range(first, count).Select(static number => string.Create(
			CultureInfo.InvariantCulture, $$"""{"pullRequestId":{{number}}}"""))) + string.Create(CultureInfo.InvariantCulture, $$"""],"count":{{count}}}""");

	/// <summary>A pull request whose title is <paramref name="title"/>.</summary>
	public static string Titled(string title)
		=> $$"""{"pullRequestId":1,"title":{{JsonSerializer.Serialize(title, TestJsonContext.Default.String)}}}""";

	/// <summary>A number as the value of a patch operation.</summary>
	public static JsonElement Number(int value) => JsonSerializer.SerializeToElement(value, TestJsonContext.Default.Int32);

	/// <summary>The call of a test, under the name of an Azure DevOps step.</summary>
	public static AzureDevOpsCall Call(string connection = "azuredevops")
		=> new("AzureDevOps/GetPullRequest", connection, "AzureDevOps/GetPullRequest");
}
