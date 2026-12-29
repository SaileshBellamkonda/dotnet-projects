// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>
/// Bodies in the shapes of the reference pages of the Slack Web API methods <c>chat.postMessage</c>, <c>chat.update</c>,
/// <c>users.lookupByEmail</c> and <c>auth.test</c>. Slack answers a refused call with status 200 and <c>ok</c> false, and a call refused for its
/// rate with status 429 and a <c>Retry-After</c> header in seconds.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class SlackReplies
{
	public const string CHANNEL = "C123ABC456";

	public const string POSTED_TIMESTAMP = "1503435956.000247";

	public const string UPDATED_TIMESTAMP = "1401383885.000061";

	public const string POSTED =
		"""{"ok":true,"channel":"C123ABC456","ts":"1503435956.000247","message":{"text":"Build finished","bot_id":"B123ABC456","type":"message","subtype":"bot_message","ts":"1503435956.000247"}}""";

	public const string UPDATED =
		"""{"ok":true,"channel":"C123ABC456","ts":"1401383885.000061","text":"Build failed","message":{"text":"Build failed","user":"U34567890"}}""";

	public const string AUTHENTICATED =
		"""{"ok":true,"url":"https://example.slack.com/","team":"Example","user":"grace","team_id":"T012AB3C4","user_id":"W012A3CDE"}""";

	/// <summary>A found user.</summary>
	public static string User(string name = "spengler", string teamId = "T012AB3C4") =>
		$$$"""{"ok":true,"user":{"id":"W012A3CDE","team_id":"{{{teamId}}}","name":"{{{name}}}","deleted":false,"real_name":"Egon Spengler","profile":{"display_name":"spengler","email":"spengler@example.com"},"is_admin":false,"is_bot":false}}""";

	/// <summary>A refused call.</summary>
	public static string Refused(string error) => $$"""{"ok":false,"error":"{{error}}"}""";
}
