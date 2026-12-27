// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// The contact details that the history tests plant. Each holds one of <see cref="Markers"/>, which nothing else in a
/// run holds, so finding a marker means a detail was recorded.
/// </summary>
internal static class PrivacySeeds
{
	public const string EMAIL = "on.call@zzseed.example";
	public const string PHONE = "+447700900123";
	public const string SLACK_CHANNEL = "zzseed-slack-channel";
	public const string TEAMS_CHANNEL = "zzseed-teams-channel";
	public const string PUSH_ID = "zzseed-push-id";
	public const string URL = "https://hooks.zzseed.example/T000/secret";
	public const string ACTOR = "Zzseed Actor <actor@zzseed.example> +447700900999";

	// Host-written text as a caller would write it; the masked types have to remove both details.
	public const string TEXT = "Write to caller@zzseed.example or call +44 7700 900456.";
	public const string MASKED_TEXT = "Write to [email] or call [phone].";

	/// <summary>Everything seeded, as an exception that quotes what it was asked to send would hold it.</summary>
	public const string ALL = $"{EMAIL} {PHONE} {SLACK_CHANNEL} {TEAMS_CHANNEL} {PUSH_ID} {URL} {ACTOR} {TEXT}";

	public static IReadOnlyList<string> Markers { get; } = ["zzseed", "7700900", "7700 900"];

	/// <summary>Creates a failure that holds every seeded value, in its message and in an inner exception.</summary>
	/// <returns>The failure.</returns>
	public static Exception Failure() => new InvalidOperationException($"Failed for {ALL}", new HttpRequestException($"Refused {ALL}"));
}
