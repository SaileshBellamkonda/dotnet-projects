// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Provides configuration options for Slack integration in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// Slack has no official .NET SDK, so <see cref="OpsRotaPlusSlackNotificationService"/> calls the Slack Web API's
/// <c>chat.postMessage</c> endpoint directly over HTTP, authenticated with a Bot User OAuth token.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>All properties are validated using data annotations.</item>
///   <item>The bot token should be stored securely using environment variables or secret management.</item>
/// </list>
/// </para>
/// </remarks>
/// <seealso href="https://api.slack.com/methods/chat.postMessage"/>
public sealed class OpsRotaPlusSlackOptions
{
	/// <summary>
	/// Gets or sets the Slack Bot User OAuth token used to authenticate API calls.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the bot token (e.g. <c>xoxb-...</c>), or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <b>Security:</b> Treat as a secret; retrieve from secure configuration sources. Never log or expose this value.
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? BotToken { get; set; }
}
