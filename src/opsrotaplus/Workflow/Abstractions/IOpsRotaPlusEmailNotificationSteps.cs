// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>Defines the step that sends an e-mail notification to a user.</summary>
/// <remarks>
/// <para>
/// The step takes a user id and looks the address up itself, so no address is recorded in workflow history.
/// </para>
/// </remarks>
public interface IOpsRotaPlusEmailNotificationSteps
{
	/// <summary>Sends an e-mail to the address stored for a user (<c>User.Email</c>).</summary>
	/// <param name="userId">The user to write to.</param>
	/// <param name="subject">The subject of the message.</param>
	/// <param name="body">The body of the message.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the e-mail was sent; <see langword="false"/>
	/// means it was not sent.
	/// </returns>
	/// <remarks>
	/// <para>
	/// An unknown or inactive user, or a user without an e-mail address, answers <see langword="false"/> and nothing is
	/// sent.
	/// </para>
	/// <para>
	/// The text is recorded in workflow history. E-mail addresses and phone numbers are masked only when the value is
	/// passed as <see cref="MaskedText"/>, which a <see langword="string"/> converts to; a step called by name with plain
	/// JSON records it as given. It must therefore hold no contact detail or URL.
	/// </para>
	/// </remarks>
	[Step(Name = "OpsRotaPlus/SendEmail", Version = "V1", Label = "Send an e-mail",
		Description = "Sends an e-mail to the address of a user.", ConnectionsMarked = true)]
	Task<bool> SendEmailAsync(Guid userId, MaskedText subject, MaskedText body, CancellationToken cancellationToken = default);
}
