// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Defines the steps that post a notification to a webhook of a user, a group or a named connection.
/// </summary>
/// <remarks>
/// <para>
/// The request goes through a workflow connection of type <c>opsrotaplus-webhook</c>, which holds the URL and the
/// authentication and has to admit the step. A connection of another type is refused.
/// </para>
/// <para>
/// No step takes a URL, so none is recorded in workflow history.
/// </para>
/// </remarks>
public interface IOpsRotaPlusWebhookNotificationSteps
{
	/// <summary>
	/// Posts a payload to the connection named by the <c>webhookConnection</c> metadata of a user.
	/// </summary>
	/// <param name="userId">The user to notify.</param>
	/// <param name="payload">The text to post as JSON.</param>
	/// <param name="context">
	/// What the engine says about the run of the step. The engine fills it and workflow history does not hold it.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the payload was sent; <see langword="false"/>
	/// means it was not sent.
	/// </returns>
	/// <remarks>
	/// <para>
	/// An unknown or inactive user, or a user without that metadata, answers <see langword="false"/> and nothing is sent.
	/// </para>
	/// <para>
	/// The metadata holds the name of the connection, never a URL.
	/// </para>
	/// <para>
	/// The payload is recorded in workflow history. E-mail addresses and phone numbers are masked only when the value is
	/// passed as <see cref="MaskedText"/>, which a <see langword="string"/> converts to; a step called by name with plain
	/// JSON records it as given. It must therefore hold no contact detail or URL.
	/// </para>
	/// </remarks>
	[Step(Name = "OpsRotaPlus/SendWebhookToUser", Version = "V1", Label = "Call the webhook of a user",
		Description = "Posts a payload to the webhook connection of a user.", ConnectionsMarked = true)]
	Task<bool> SendWebhookToUserAsync(Guid userId, MaskedText payload, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Posts a payload to the connection named by the <c>webhookConnection</c> metadata of a group (a team).
	/// </summary>
	/// <param name="groupId">The group to notify.</param>
	/// <param name="payload">The text to post as JSON.</param>
	/// <param name="context">
	/// What the engine says about the run of the step. The engine fills it and workflow history does not hold it.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the payload was sent; <see langword="false"/>
	/// means it was not sent.
	/// </returns>
	/// <remarks>
	/// <para>
	/// An unknown or inactive group, or a group without that metadata, answers <see langword="false"/> and nothing is sent.
	/// </para>
	/// <para>
	/// The metadata holds the name of the connection, never a URL.
	/// </para>
	/// <para>
	/// The payload is recorded in workflow history. E-mail addresses and phone numbers are masked only when the value is
	/// passed as <see cref="MaskedText"/>, which a <see langword="string"/> converts to; a step called by name with plain
	/// JSON records it as given. It must therefore hold no contact detail or URL.
	/// </para>
	/// </remarks>
	[Step(Name = "OpsRotaPlus/SendWebhookToGroup", Version = "V1", Label = "Call the webhook of a group",
		Description = "Posts a payload to the webhook connection of a group.", ConnectionsMarked = true)]
	Task<bool> SendWebhookToGroupAsync(Guid groupId, MaskedText payload, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Posts a payload to a named webhook connection.</summary>
	/// <param name="connectionName">The name of a connection of type <c>opsrotaplus-webhook</c>.</param>
	/// <param name="payload">The text to post as JSON.</param>
	/// <param name="context">
	/// What the engine says about the run of the step. The engine fills it and workflow history does not hold it.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the payload was sent; <see langword="false"/>
	/// means it was not sent.
	/// </returns>
	/// <remarks>
	/// <para>
	/// A missing name answers <see langword="false"/> and nothing is sent.
	/// </para>
	/// <para>
	/// The name is looked up among the declared workflow connections.
	/// </para>
	/// <para>
	/// The payload is recorded in workflow history. E-mail addresses and phone numbers are masked only when the value is
	/// passed as <see cref="MaskedText"/>, which a <see langword="string"/> converts to; a step called by name with plain
	/// JSON records it as given. It must therefore hold no contact detail or URL.
	/// </para>
	/// </remarks>
	[Step(Name = "OpsRotaPlus/SendWebhookToConnection", Version = "V1", Label = "Call a webhook connection",
		Description = "Posts a payload to a webhook connection.", ConnectionsMarked = true)]
	Task<bool> SendWebhookToConnectionAsync([ConnectionName("opsrotaplus-webhook")] string connectionName, MaskedText payload, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
