// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using GoldBull.Workflow.Steps.Jira.Internal;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The fields of an issue that the client tests read.</summary>
internal sealed record IssueFields(string? Summary);

/// <summary>The members of an issue that the client tests read.</summary>
internal sealed record IssueReply(string Key, IssueFields? Fields = null);

/// <summary>The body of a request that the client tests send.</summary>
internal sealed record IssueBody(string Summary);

/// <summary>The JSON of the types that the client tests send and read, named as Jira names its members.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(IssueReply))]
[JsonSerializable(typeof(IssueBody))]
[JsonSerializable(typeof(string))]
internal sealed partial class TestJsonContext : JsonSerializerContext;

/// <summary>
/// Answers as the documentation of the Jira Cloud REST APIs shows them for an issue and for the refusals of the platform API, of the service
/// management API and of the gateway of <c>api.atlassian.com</c>, cut to the members that matter here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class JiraReplies
{
	/// <summary>The name of the connection of the test hosts.</summary>
	public const string CONNECTION = "jira";

	public const string ISSUE_PATH = "rest/api/3/issue/OPS-12";

	public const string ISSUE = """{"id":"10012","key":"OPS-12","fields":{"summary":"Found a bug"}}""";

	public const string NOT_FOUND =
		"""{"errorMessages":["Issue does not exist or you do not have permission to see it."],"errors":{}}""";

	public const string FIELD_ERRORS =
		"""{"errorMessages":[],"errors":{"summary":"You must specify a summary of the issue.","project":"project is required"}}""";

	public const string SERVICE_DESK_ERROR =
		"""{"errorMessage":"The request type was not found.","i18nErrorMessage":{"i18nKey":"sd.error.request-type.not-found","parameters":[]}}""";

	public const string GATEWAY_ERROR = """{"code":401,"message":"Unauthorized; scope does not match"}""";

	public const string LIMIT = """{"errorMessages":["Rate limit exceeded."],"errors":{}}""";

	public static JsonTypeInfo<IssueReply> Issue => TestJsonContext.Default.IssueReply;

	public static JsonTypeInfo<IssueBody> NewIssue => TestJsonContext.Default.IssueBody;

	/// <summary>An issue whose summary is <paramref name="summary"/>.</summary>
	public static string Summarized(string summary)
		=> $$$"""{"key":"OPS-12","fields":{"summary":{{{JsonSerializer.Serialize(summary, TestJsonContext.Default.String)}}}}}""";

	/// <summary>The call of a test, under the name of a Jira step.</summary>
	public static JiraCall Call(string connection = "jira")
		=> new("Jira/GetIssue", connection, "Jira/GetIssue");
}
