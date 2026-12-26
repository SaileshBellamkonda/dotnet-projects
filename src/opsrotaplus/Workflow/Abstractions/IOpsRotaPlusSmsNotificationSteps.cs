// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Defines the step that sends an SMS to a user. The status lookup is <see cref="IOpsRotaPlusSmsStatusSteps"/>.
/// </summary>
/// <remarks>
/// <para>
/// The step takes a user id and looks the phone number up itself, so no number is recorded in workflow history.
/// </para>
/// </remarks>
public interface IOpsRotaPlusSmsNotificationSteps
{
	/// <summary>Sends an SMS to the phone number stored for a user (<c>User.Phone</c>).</summary>
	/// <param name="userId">The user to write to.</param>
	/// <param name="message">The text of the SMS.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the provider's message id, or <see langword="null"/>, which means it was
	/// not sent.
	/// </returns>
	/// <remarks>
	/// <para>
	/// An unknown or inactive user, or a user without a phone number, answers <see langword="null"/> and nothing is sent.
	/// </para>
	/// <para>
	/// <see cref="IOpsRotaPlusSmsStatusSteps"/> takes the returned id to look up the status of the message.
	/// </para>
	/// <para>
	/// The text is recorded in workflow history. E-mail addresses and phone numbers are masked only when the value is
	/// passed as <see cref="MaskedText"/>, which a <see langword="string"/> converts to; a step called by name with plain
	/// JSON records it as given. It must therefore hold no contact detail or URL.
	/// </para>
	/// </remarks>
	[Step(Name = "OpsRotaPlus/SendSms", Version = "V1", Label = "Send an SMS",
		Description = "Sends an SMS to the phone number of a user.", ConnectionsMarked = true)]
	Task<string?> SendSmsAsync(Guid userId, MaskedText message, CancellationToken cancellationToken = default);
}
