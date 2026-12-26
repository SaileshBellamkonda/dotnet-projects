// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>Defines the steps that send a Slack message to a user, a group or a named target.</summary>
/// <remarks>
/// <para>
/// There is one step for each kind of target. None of them takes a channel: each looks it up itself.
/// </para>
/// </remarks>
public interface IOpsRotaPlusSlackNotificationSteps
{
	/// <summary>
	/// Sends a message to the channel named by the <c>slackChannelId</c> metadata of a user.
	/// </summary>
	/// <param name="userId">The user to write to.</param>
	/// <param name="message">The text of the message.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the message was sent; <see langword="false"/>
	/// means it was not sent.
	/// </returns>
	/// <remarks>
	/// <para>
	/// An unknown or inactive user, or a user without that metadata, answers <see langword="false"/> and nothing is sent.
	/// </para>
	/// <para>
	/// The text is recorded in workflow history. E-mail addresses and phone numbers are masked only when the value is
	/// passed as <see cref="MaskedText"/>, which a <see langword="string"/> converts to; a step called by name with plain
	/// JSON records it as given. It must therefore hold no contact detail or URL.
	/// </para>
	/// </remarks>
	[Step(Name = "OpsRotaPlus/SendSlackMessageToUser", Version = "V1", Label = "Send a Slack message to a user",
		Description = "Sends a Slack message to the channel of a user.", ConnectionsMarked = true)]
	Task<bool> SendSlackMessageToUserAsync(Guid userId, MaskedText message, CancellationToken cancellationToken = default);

	/// <summary>
	/// Sends a message to the channel named by the <c>slackChannelId</c> metadata of a group (a team).
	/// </summary>
	/// <param name="groupId">The group to write to.</param>
	/// <param name="message">The text of the message.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the message was sent; <see langword="false"/>
	/// means it was not sent.
	/// </returns>
	/// <remarks>
	/// <para>
	/// An unknown or inactive group, or a group without that metadata, answers <see langword="false"/> and nothing is sent.
	/// </para>
	/// <para>
	/// The text is recorded in workflow history. E-mail addresses and phone numbers are masked only when the value is
	/// passed as <see cref="MaskedText"/>, which a <see langword="string"/> converts to; a step called by name with plain
	/// JSON records it as given. It must therefore hold no contact detail or URL.
	/// </para>
	/// </remarks>
	[Step(Name = "OpsRotaPlus/SendSlackMessageToGroup", Version = "V1", Label = "Send a Slack message to a group",
		Description = "Sends a Slack message to the channel of a group.", ConnectionsMarked = true)]
	Task<bool> SendSlackMessageToGroupAsync(Guid groupId, MaskedText message, CancellationToken cancellationToken = default);

	/// <summary>Sends a message to the Slack channel the host configured under a name.</summary>
	/// <param name="targetName">The configured name of the target.</param>
	/// <param name="message">The text of the message.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the message was sent; <see langword="false"/>
	/// means it was not sent.
	/// </returns>
	/// <remarks>
	/// <para>
	/// A name the host did not configure answers <see langword="false"/> and nothing is sent.
	/// </para>
	/// <para>
	/// The text is recorded in workflow history. E-mail addresses and phone numbers are masked only when the value is
	/// passed as <see cref="MaskedText"/>, which a <see langword="string"/> converts to; a step called by name with plain
	/// JSON records it as given. It must therefore hold no contact detail or URL.
	/// </para>
	/// </remarks>
	[Step(Name = "OpsRotaPlus/SendSlackMessageToTarget", Version = "V1", Label = "Send a Slack message to a named target",
		Description = "Sends a Slack message to a target the host configured by name.", ConnectionsMarked = true)]
	Task<bool> SendSlackMessageToTargetAsync(string targetName, MaskedText message, CancellationToken cancellationToken = default);
}
