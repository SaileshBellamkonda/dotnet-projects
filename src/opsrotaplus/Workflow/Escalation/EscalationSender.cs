// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Connections;
using GoldBull.OpsRotaPlus.Workflow.Internal;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Sends a composed message to one user or to the channel of a group, and asks a provider whether it arrived.
/// </summary>
/// <remarks>
/// Every failure of a provider, a connection or the contact resolver leaves here as a
/// <see cref="NotificationFailedException"/>, which names the channel, the provider, a status and the user or group id only.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class EscalationSender(
	IServiceProvider services,
	IOpsRotaPlusContactResolver contacts,
	WebhookConnectionSender webhooks,
	IOptions<OpsRotaPlusStepsOptions> options)
{
	private readonly OpsRotaPlusStepsOptions _options = options.Value;

	/// <summary>Gets a value indicating whether the host registered what the channel sends through.</summary>
	/// <param name="channel">The channel.</param>
	/// <returns><see langword="true"/> when a send can be attempted.</returns>
	public bool IsConfigured(NotificationType channel) => IsConfigured(services, _options, channel);

	/// <summary>Gets a value indicating whether the host registered what the channel sends through.</summary>
	/// <param name="services">The services of the host.</param>
	/// <param name="options">The options that name the service keys.</param>
	/// <param name="channel">The channel.</param>
	/// <returns><see langword="true"/> when a send can be attempted.</returns>
	public static bool IsConfigured(IServiceProvider services, OpsRotaPlusStepsOptions options, NotificationType channel) => channel switch
	{
		NotificationType.Email => services.GetKeyedService<IOpsRotaPlusEmailNotificationService>(options.EmailServiceKey) is not null,
		NotificationType.Sms => services.GetKeyedService<IOpsRotaPlusSmsNotificationService>(options.SmsServiceKey) is not null,
		NotificationType.PhoneCall => services.GetKeyedService<IOpsRotaPlusPhoneCallNotificationService>(options.PhoneCallServiceKey) is not null,
		NotificationType.PushNotification => services.GetKeyedService<IOpsRotaPlusPushNotificationService>(options.PushServiceKey) is not null,
		NotificationType.Slack => services.GetKeyedService<IOpsRotaPlusSlackNotificationService>(options.SlackServiceKey) is not null,
		NotificationType.MicrosoftTeams => services.GetKeyedService<IOpsRotaPlusTeamsNotificationService>(options.TeamsServiceKey) is not null,
		NotificationType.Webhook => services.GetKeyedService<IConnectionSource>(options.WebhookServiceKey) is not null
			&& services.GetKeyedService<IConnectionHttpClientProvider>(options.WebhookServiceKey) is not null,
		_ => false,
	};

	/// <summary>Gets a value indicating whether a group can have an address of its own on the channel.</summary>
	/// <param name="channel">The channel.</param>
	/// <returns><see langword="true"/> for Slack, Teams and webhooks.</returns>
	public static bool HasGroupChannels(NotificationType channel)
		=> channel is NotificationType.Slack or NotificationType.MicrosoftTeams or NotificationType.Webhook;

	/// <summary>Tells why a page was not made at all, in words for the history of the alert.</summary>
	/// <param name="outcome">What the page answered.</param>
	/// <returns>The reason, or <see langword="null"/> when the recipient could be paged.</returns>
	public static string? WhyUnreachable(AlertNotificationOutcome outcome) => outcome switch
	{
		AlertNotificationOutcome.NoAddress => "no address",
		AlertNotificationOutcome.ChannelNotConfigured => "no service for the channel",
		_ => null,
	};

	/// <summary>Looks up the channel of a group.</summary>
	/// <param name="groupId">The id of the group.</param>
	/// <param name="channel">The channel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the address, or <see langword="null"/> when the group has none on this channel.</returns>
	public Task<string?> ResolveGroupAsync(Guid groupId, NotificationType channel, CancellationToken cancellationToken)
		=> HasGroupChannels(channel)
			? NotificationCall.RunAsync(
				$"{channel} contact resolver {contacts.GetType().Name}",
				$"group {groupId}",
				() => contacts.ResolveGroupAddressAsync(groupId, channel, cancellationToken),
				cancellationToken)
			: Task.FromResult<string?>(null);

	/// <summary>Looks up where a user is reached on a channel.</summary>
	/// <param name="userId">The id of the user.</param>
	/// <param name="channel">The channel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the address, or <see langword="null"/> when there is none.</returns>
	public Task<string?> ResolveAsync(Guid userId, NotificationType channel, CancellationToken cancellationToken)
		=> NotificationCall.RunAsync(
			$"{channel} contact resolver {contacts.GetType().Name}",
			Subject(userId),
			() => contacts.ResolveUserAddressAsync(userId, channel, cancellationToken),
			cancellationToken);

	/// <summary>Sends a message to the address of a user or group. The channel has to be configured.</summary>
	/// <param name="channel">The channel.</param>
	/// <param name="address">The address that <see cref="ResolveAsync"/> or <see cref="ResolveGroupAsync"/> answered.</param>
	/// <param name="subject">Whom the send is for, by id, such as "user" or "group" followed by the id.</param>
	/// <param name="alertId">The id of the alert.</param>
	/// <param name="message">The message.</param>
	/// <param name="stepName">The name of the sending step, which a webhook connection admits or refuses.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the message or call id of the provider, or <see langword="null"/> for a channel without one.</returns>
	/// <exception cref="NotificationFailedException">Thrown when the send failed or the provider did not accept it.</exception>
	public async Task<string?> SendAsync(
		NotificationType channel,
		string address,
		string subject,
		Guid alertId,
		AlertMessage message,
		string? stepName,
		CancellationToken cancellationToken)
	{
		switch (channel)
		{
			case NotificationType.Sms:
				IOpsRotaPlusSmsNotificationService sms = Service<IOpsRotaPlusSmsNotificationService>(_options.SmsServiceKey)!;
				return await CallAsync(channel, sms, subject, () => sms.SendSmsAsync(address, message.Body, cancellationToken), cancellationToken).ConfigureAwait(false)
					?? throw Refused(channel, sms, subject);

			case NotificationType.PhoneCall:
				IOpsRotaPlusPhoneCallNotificationService phone = Service<IOpsRotaPlusPhoneCallNotificationService>(_options.PhoneCallServiceKey)!;
				return await CallAsync(channel, phone, subject, () => phone.MakePhoneCallAsync(address, message.Body, cancellationToken), cancellationToken).ConfigureAwait(false)
					?? throw Refused(channel, phone, subject);

			case NotificationType.Email:
				IOpsRotaPlusEmailNotificationService email = Service<IOpsRotaPlusEmailNotificationService>(_options.EmailServiceKey)!;
				await AcceptAsync(channel, email, subject, () => email.SendEmailAsync(address, message.Subject, message.Body, cancellationToken), cancellationToken).ConfigureAwait(false);
				return null;

			case NotificationType.PushNotification:
				IOpsRotaPlusPushNotificationService push = Service<IOpsRotaPlusPushNotificationService>(_options.PushServiceKey)!;
				await AcceptAsync(channel, push, subject, () => push.SendPushNotificationAsync(address, message.Body, cancellationToken), cancellationToken).ConfigureAwait(false);
				return null;

			case NotificationType.Slack:
				IOpsRotaPlusSlackNotificationService slack = Service<IOpsRotaPlusSlackNotificationService>(_options.SlackServiceKey)!;
				await AcceptAsync(channel, slack, subject, () => slack.SendSlackMessageAsync(address, message.Body, cancellationToken), cancellationToken).ConfigureAwait(false);
				return null;

			case NotificationType.MicrosoftTeams:
				IOpsRotaPlusTeamsNotificationService teams = Service<IOpsRotaPlusTeamsNotificationService>(_options.TeamsServiceKey)!;
				await AcceptAsync(channel, teams, subject, () => teams.SendTeamsMessageAsync(address, message.Body, cancellationToken), cancellationToken).ConfigureAwait(false);
				return null;

			case NotificationType.Webhook:
				// The sender throws on any answer that is not a success.
				JsonObject payload = new() { ["alertId"] = alertId, ["subject"] = message.Subject, ["body"] = message.Body };
				_ = await webhooks.SendAsync(address, payload.ToJsonString(), stepName, subject, cancellationToken).ConfigureAwait(false);
				return null;

			default:
				throw new ArgumentOutOfRangeException(nameof(channel));
		}
	}

	/// <summary>Asks the provider of a text message or call whether it arrived.</summary>
	/// <param name="channel">The channel of the page.</param>
	/// <param name="messageId">The message or call id of the provider.</param>
	/// <param name="userId">The id of the user who was paged.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what the provider reports, or <see cref="DeliveryOutcomeV1.Unknown"/> when nothing can be asked.</returns>
	public async Task<DeliveryOutcomeV1> CheckAsync(NotificationType channel, string messageId, Guid userId, CancellationToken cancellationToken)
	{
		if (channel == NotificationType.Sms && Service<IOpsRotaPlusSmsStatusService>(_options.SmsServiceKey) is { } sms)
		{
			SmsStatus status = await CallAsync(channel, sms, Subject(userId), () => sms.GetSmsStatusAsync(messageId, cancellationToken), cancellationToken).ConfigureAwait(false);

			// A partly delivered message does not count: the person is treated as not reached.
			return status switch
			{
				SmsStatus.Delivered => DeliveryOutcomeV1.Delivered,
				SmsStatus.Failed or SmsStatus.Undelivered or SmsStatus.PartiallyDelivered or SmsStatus.Cancelled => DeliveryOutcomeV1.Failed,
				_ => DeliveryOutcomeV1.Unknown,
			};
		}

		if (channel == NotificationType.PhoneCall && Service<IOpsRotaPlusPhoneCallNotificationService>(_options.PhoneCallServiceKey) is { } phone)
		{
			PhoneCallStatus status = await CallAsync(channel, phone, Subject(userId), () => phone.GetPhoneCallStatusAsync(messageId, cancellationToken), cancellationToken).ConfigureAwait(false);

			return status switch
			{
				PhoneCallStatus.Completed => DeliveryOutcomeV1.Delivered,
				PhoneCallStatus.Busy or PhoneCallStatus.Failed or PhoneCallStatus.NoAnswer or PhoneCallStatus.Cancelled => DeliveryOutcomeV1.Failed,
				_ => DeliveryOutcomeV1.Unknown,
			};
		}

		return DeliveryOutcomeV1.Unknown;
	}

	private static string Subject(Guid userId) => $"user {userId}";

	private static Task<TResult> CallAsync<TResult>(NotificationType channel, object service, string subject, Func<Task<TResult>> call, CancellationToken cancellationToken)
		=> NotificationCall.RunAsync($"{channel} provider {service.GetType().Name}", subject, call, cancellationToken);

	private static async Task AcceptAsync(NotificationType channel, object service, string subject, Func<Task<bool>> call, CancellationToken cancellationToken)
	{
		if (!await CallAsync(channel, service, subject, call, cancellationToken).ConfigureAwait(false))
		{
			throw Refused(channel, service, subject);
		}
	}

	private static NotificationFailedException Refused(NotificationType channel, object service, string subject)
		=> new($"The {channel} provider {service.GetType().Name} did not accept the send for {subject}.");

	private TService? Service<TService>(string? serviceKey)
		where TService : class
		=> services.GetKeyedService<TService>(serviceKey);
}
