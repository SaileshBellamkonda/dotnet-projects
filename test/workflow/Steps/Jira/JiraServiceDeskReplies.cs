// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Answers to the service desk steps, in the shapes that the Jira Service Management Cloud REST API documents for <c>request</c>, its comments and
/// transitions and the fields of a request type, and that the platform API documents for comments, cut to the members that matter here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class JiraServiceDeskReplies
{
	public const string AGENT_URL = "https://your-domain.atlassian.net/browse/HELP-12";

	/// <summary>A request, also a new one.</summary>
	public const string REQUEST = """
		{"issueId":"10012","issueKey":"HELP-12","summary":"New mouse","requestTypeId":"25","serviceDeskId":"1",
			"currentStatus":{"status":"Waiting for support","statusCategory":"NEW"},
			"requestFieldValues":[
				{"fieldId":"summary","label":"What do you need?","value":"New mouse"},
				{"fieldId":"description","label":"Why do you need this?","value":"first\nsecond"}],
			"_links":{"web":"https://your-domain.atlassian.net/servicedesk/customer/portal/1/HELP-12",
				"agent":"https://your-domain.atlassian.net/browse/HELP-12"}}
		""";

	/// <summary>The fields of a request type that has the field <c>Labels</c>.</summary>
	public const string FIELDS = """
		{"canRaiseOnBehalfOf":true,"requestTypeFields":[
			{"fieldId":"summary","name":"What do you need?","required":true},{"fieldId":"labels","name":"Labels","required":false}]}
		""";

	/// <summary>The fields of a request type that has no field <c>Labels</c>.</summary>
	public const string FIELDS_WITHOUT_LABELS = """{"requestTypeFields":[{"fieldId":"summary","name":"What do you need?","required":true}]}""";

	/// <summary>A new comment that only agents see.</summary>
	public const string COMMENT = """{"id":"1000","body":"done","public":false}""";

	/// <summary>A new comment that the customer sees.</summary>
	public const string PUBLIC_COMMENT = """{"id":"1000","body":"done","public":true}""";

	/// <summary>The first page of the transitions of a request, with more to follow.</summary>
	public const string FIRST_TRANSITIONS = """{"start":0,"size":2,"isLastPage":false,"values":[{"id":"1","name":"Close"},{"id":"2","name":"Escalate"}]}""";

	/// <summary>The last page of the transitions of a request.</summary>
	public const string LAST_TRANSITIONS = """{"start":2,"size":1,"isLastPage":true,"values":[{"id":"3","name":"Reopen"}]}""";

	/// <summary>The newest comments of an issue, one of them by the account.</summary>
	public const string COMMENTS = $$$"""{"comments":[{"id":"1000","author":{"accountId":"{{{JiraIssueReplies.ME}}}"} }]}""";

	/// <summary>Comments by their ids, one with the property of a key.</summary>
	public static string Listed(string marker)
		=> $$$"""{"values":[{"id":"1000","author":{"accountId":"{{{JiraIssueReplies.ME}}}"},"jsdPublic":false,"properties":[{"key":"{{{marker}}}"}]}]}""";
}
