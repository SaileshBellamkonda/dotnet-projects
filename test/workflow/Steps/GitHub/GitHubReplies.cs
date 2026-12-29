// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using GoldBull.Workflow.Steps.GitHub.Internal;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The members of an issue that the client tests read.</summary>
internal sealed record IssueReply(long Number, string? Title, string? HtmlUrl);

/// <summary>The body of a request that creates an issue.</summary>
internal sealed record IssueBody(string Title);

/// <summary>The JSON of the types that the client tests send and read, named as GitHub names its members.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(IssueReply))]
[JsonSerializable(typeof(List<IssueReply>))]
[JsonSerializable(typeof(IssueBody))]
internal sealed partial class TestJsonContext : JsonSerializerContext;

/// <summary>
/// Answers as the GitHub REST API documentation shows them for an issue, a list of issues, the refusals and the two rate limits, cut to the members
/// that matter here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class GitHubReplies
{
	public const string ISSUE =
		"""{"id":1,"number":1347,"state":"open","title":"Found a bug","html_url":"https://github.com/octocat/Hello-World/issues/1347"}""";

	public const string NOT_FOUND = """{"message":"Not Found","documentation_url":"https://docs.github.com/rest","status":"404"}""";

	public const string INVALID =
		"""{"message":"Validation Failed","errors":[{"resource":"Issue","field":"title","code":"missing_field"}],"status":"422"}""";

	public const string PERMISSION = """{"message":"Resource not accessible by personal access token","status":"403"}""";

	public const string PRIMARY_LIMIT = """{"message":"API rate limit exceeded for user ID 1.","status":"403"}""";

	public const string SECONDARY_LIMIT =
		"""{"message":"You have exceeded a secondary rate limit. Please wait a few minutes before you try again.","status":"403"}""";

	public static JsonTypeInfo<IssueReply> Issue => TestJsonContext.Default.IssueReply;

	public static JsonTypeInfo<List<IssueReply>> Issues => TestJsonContext.Default.ListIssueReply;

	public static JsonTypeInfo<IssueBody> NewIssue => TestJsonContext.Default.IssueBody;

	/// <summary>A page of issues with the numbers from <paramref name="first"/> on.</summary>
	public static string Page(int first, int count)
		=> "[" + string.Join(',', Enumerable.Range(first, count).Select(static number => string.Create(
			CultureInfo.InvariantCulture, $$"""{"number":{{number}},"title":"Issue {{number}}"}"""))) + "]";

	/// <summary>An issue whose title is <paramref name="title"/>.</summary>
	public static string Titled(string title)
		=> $$"""{"number":1,"title":{{JsonSerializer.Serialize(title, TestJsonContext.Default.String)}}}""";

	/// <summary>The call of a test, under the name of a GitHub step.</summary>
	public static GitHubCall Call(string connection = "github") => new("GitHub/GetIssue", connection, "GitHub/GetIssue");
}
