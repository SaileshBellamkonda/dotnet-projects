// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

using GoldBull.Utils.Markers;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Answers to the issue steps, in the shapes that the Jira Cloud platform REST API version 3 documents for <c>myself</c>, <c>search/jql</c>,
/// <c>issue</c> and a created issue, cut to the members that matter here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class JiraIssueReplies
{
	public const string ME = "5b10a2844c20165700ede21g";

	public const string OTHER = "5b10ac8d82e05b22cc7d4ef5";

	public const string MYSELF = $$"""{"accountId":"{{ME}}","emailAddress":"bot@example.com","displayName":"Bot"}""";

	/// <summary>A created issue.</summary>
	public const string CREATED = """{"id":"10012","key":"OPS-12","self":"https://your-domain.atlassian.net/rest/api/3/issue/10012"}""";

	/// <summary>A search that finds nothing, which is its last page.</summary>
	public const string NOTHING = """{"issues":[],"isLast":true}""";

	public const string ISSUE = """
		{"id":"10012","key":"OPS-12","fields":{
			"summary":"Found a bug",
			"description":{"version":1,"type":"doc","content":[{"type":"paragraph","content":[
				{"type":"text","text":"first"},{"type":"hardBreak"},{"type":"text","text":"second"}]}]},
			"issuetype":{"id":"10001","name":"Bug"},
			"status":{"id":"1","name":"To Do"},
			"labels":["ops","gb-idem-0123456789abcdef0123456789abcdef","urgent"]}}
		""";

	/// <summary>A search that finds the issue that was created for a key, by an account.</summary>
	public static string Found(string key, string creator = ME, long id = 10012, string issueKey = "OPS-12")
		=> $$$"""{"issues":[{{{Issue(IdempotencyMarker.For(key), creator, id, issueKey)}}}],"isLast":true}""";

	/// <summary>One issue of a search, with a label.</summary>
	public static string Issue(string label, string creator, long id, string issueKey)
		=> string.Create(
			CultureInfo.InvariantCulture,
			$$$"""{"id":"{{{id}}}","key":"{{{issueKey}}}","fields":{"summary":"Found a bug","status":{"name":"To Do"},"labels":["ops",{{{Quoted(label)}}}],"creator":{"accountId":"{{{creator}}}"} } }""");

	/// <summary>A text as a JSON string.</summary>
	public static string Quoted(string text) => JsonSerializer.Serialize(text, TestJsonContext.Default.String);
}
