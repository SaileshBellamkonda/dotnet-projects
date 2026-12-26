// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>Defines the step that sends a push notification to a user.</summary>
/// <remarks>
/// <para>
/// The step takes a user id and looks the push recipient up in the metadata of the user.
/// </para>
/// </remarks>
public interface IOpsRotaPlusPushNotificationSteps
{
	/// <summary>
	/// Sends a push notification to the recipient named by the <c>pushRecipientId</c> metadata of a user.
	/// </summary>
	/// <param name="userId">The user to notify.</param>
	/// <param name="message">The text of the notification.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the notification was sent;
	/// <see langword="false"/> means it was not sent.
	/// </returns>
	/// <remarks>
	/// <para>
	/// An unknown or inactive user, or a user without a push recipient, answers <see langword="false"/> and nothing is
	/// sent.
	/// </para>
	/// <para>
	/// The text is recorded in workflow history. E-mail addresses and phone numbers are masked only when the value is
	/// passed as <see cref="MaskedText"/>, which a <see langword="string"/> converts to; a step called by name with plain
	/// JSON records it as given. It must therefore hold no contact detail or URL.
	/// </para>
	/// </remarks>
	[Step(Name = "OpsRotaPlus/SendPushNotification", Version = "V1", Label = "Send a push notification",
		Description = "Sends a push notification to a user.", ConnectionsMarked = true)]
	Task<bool> SendPushNotificationAsync(Guid userId, MaskedText message, CancellationToken cancellationToken = default);
}
