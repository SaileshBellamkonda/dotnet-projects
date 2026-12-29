// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using GoldBull.Workflow.Steps.GitLab.Internal;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The members of an issue that the client tests read.</summary>
internal sealed record IssueReply(long Iid, string? Title, string? WebUrl);

/// <summary>The body of a request that creates an issue.</summary>
internal sealed record IssueBody(string Title);

/// <summary>The JSON of the types that the client tests send and read, named as GitLab names its members.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(IssueReply))]
[JsonSerializable(typeof(List<IssueReply>))]
[JsonSerializable(typeof(IssueBody))]
internal sealed partial class TestJsonContext : JsonSerializerContext;

/// <summary>
/// Answers as the GitLab REST API documentation shows them for an issue, a list of issues, the refusals and the rate limit, cut to the members that
/// matter here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class GitLabReplies
{
	public const string ISSUE =
		"""{"id":76,"iid":6,"project_id":42,"state":"opened","title":"Found a bug","web_url":"https://gitlab.com/group/project/-/issues/6"}""";

	public const string NOT_FOUND = """{"message":"404 Project Not Found"}""";

	public const string INVALID = """{"message":{"title":["can't be blank","is too short"],"labels":["is invalid"]}}""";

	public const string BAD_REQUEST = """{"error":"title is missing"}""";

	public const string SCOPE =
		"""{"error":"insufficient_scope","error_description":"The request requires higher privileges than provided by the access token.","scope":"api"}""";

	public const string LIMIT = """{"message":{"error":"This endpoint has been requested too many times. Try again later."}}""";

	public static JsonTypeInfo<IssueReply> Issue => TestJsonContext.Default.IssueReply;

	public static JsonTypeInfo<List<IssueReply>> Issues => TestJsonContext.Default.ListIssueReply;

	public static JsonTypeInfo<IssueBody> NewIssue => TestJsonContext.Default.IssueBody;

	/// <summary>A page of issues with the numbers from <paramref name="first"/> on.</summary>
	public static string Page(int first, int count)
		=> "[" + string.Join(',', Enumerable.Range(first, count).Select(static number => string.Create(
			CultureInfo.InvariantCulture, $$"""{"iid":{{number}},"title":"Issue {{number}}"}"""))) + "]";

	/// <summary>An issue whose title is <paramref name="title"/>.</summary>
	public static string Titled(string title)
		=> $$"""{"iid":1,"title":{{JsonSerializer.Serialize(title, TestJsonContext.Default.String)}}}""";

	/// <summary>The call of a test, under the name of a GitLab step.</summary>
	public static GitLabCall Call(string connection = "gitlab") => new("GitLab/GetIssue", connection, "GitLab/GetIssue");
}
