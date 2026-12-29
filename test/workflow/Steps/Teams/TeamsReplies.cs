// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Answers of the Bot Connector service, of a Workflows webhook and of the token endpoint, as their documentation shows them.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class TeamsReplies
{
	public const string CONVERSATION = "19:abc@thread.tacv2";

	public const string ACTIVITY_ID = "1500000000000";

	public const string POSTED = """{"id":"1500000000000"}""";

	/// <summary>Builds the answer of the token endpoint.</summary>
	public static string Token(string accessToken) => $$"""{"token_type":"Bearer","expires_in":3599,"ext_expires_in":3599,"access_token":"{{accessToken}}"}""";

	/// <summary>Builds the body of a refusal.</summary>
	public static string Refused(string code, string message = "The request was refused.") => $$$"""{"error":{"code":"{{{code}}}","message":"{{{message}}}"}}""";
}
