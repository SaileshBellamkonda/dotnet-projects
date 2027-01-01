// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.OpsRotaPlus.Workflow.Internal;

namespace GoldBull.OpsRotaPlus.Workflow.HandOver;

/// <summary>Sends the notice of an override to one person.</summary>
/// <remarks>The message is written here and not passed in, so that history records neither names nor addresses.</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class OpsRotaPlusHandOverSteps(
	IOpsRotaPlusOverrideStore overrides,
	IOpsRotaPlusDataOperations data,
	EscalationSender sender) : IOpsRotaPlusHandOverSteps
{
	private const string STEP_NAME = "OpsRotaPlus/NotifyHandOver";

	private static readonly NotificationType[] _personalChannels = [NotificationType.Email, NotificationType.Sms, NotificationType.PushNotification];

	/// <inheritdoc/>
	public async Task<bool> NotifyHandOverAsync(NotifyHandOverRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		// An override that was cancelled meanwhile takes nobody's place any more.
		if (await overrides.GetAsync(request.OverrideId, cancellationToken).ConfigureAwait(false) is not { } found
			|| (!request.Cancelled && found.CancelledAt is not null))
		{
			return false;
		}

		AlertMessage message = await ComposeAsync(found, request, cancellationToken).ConfigureAwait(false);
		string subject = $"user {request.UserId}";
		bool sent = false;

		foreach (NotificationType channel in _personalChannels)
		{
			if (!sender.IsConfigured(channel))
			{
				continue;
			}

			try
			{
				if (await sender.ResolveAsync(request.UserId, channel, cancellationToken).ConfigureAwait(false) is { } address)
				{
					_ = await sender.SendAsync(channel, address, subject, found.Id, message, STEP_NAME, cancellationToken).ConfigureAwait(false);
					sent = true;
				}
			}
			catch (NotificationFailedException)
			{
				// Another channel may still get through; without one the step fails below.
			}
		}

		if (!sent)
		{
			throw new NotificationFailedException($"No channel confirmed the notice for {subject}.");
		}

		if (!request.Cancelled && request.UserId == found.UserId)
		{
			_ = await overrides.MarkNotifiedAsync(found.Id, cancellationToken).ConfigureAwait(false);
		}

		return true;
	}

	private async Task<AlertMessage> ComposeAsync(OnCallOverride item, NotifyHandOverRequestV1 request, CancellationToken cancellationToken)
	{
		AssignmentGroup? group = await data.GetAssignmentGroupByIdAsync(item.AssignmentGroupId, cancellationToken).ConfigureAwait(false);
		string groupName = group?.GroupName ?? "an assignment group";
		string range = string.Create(CultureInfo.InvariantCulture, $"from {item.StartTime:yyyy-MM-dd HH:mm} to {item.EndTime:yyyy-MM-dd HH:mm} UTC");
		string replaced = item.ReplacedUserId is { } replacedId
			? await NameAsync(replacedId, cancellationToken).ConfigureAwait(false)
			: "the whole group";
		string replacing = await NameAsync(item.UserId, cancellationToken).ConfigureAwait(false);
		string what = $"{replacing} takes over for {replaced} in {groupName} {range}.";

		return new AlertMessage
		{
			Subject = Cut(request.Cancelled ? $"On-call override cancelled: {groupName}" : $"On-call override: {groupName}", AlertMessage.MaxSubjectLength),
			Body = Cut(request.Cancelled ? $"This override is cancelled: {what}" : what, AlertMessage.MaxBodyLength),
		};
	}

	private async Task<string> NameAsync(Guid userId, CancellationToken cancellationToken)
	{
		User? user = await data.GetUserByIdAsync(userId, cancellationToken).ConfigureAwait(false);

		return user is null ? "a removed user" : string.IsNullOrWhiteSpace(user.FullName) ? user.UserId : user.FullName;
	}

	private static string Cut(string text, int length) => text.Length <= length ? text : text[..length];
}
