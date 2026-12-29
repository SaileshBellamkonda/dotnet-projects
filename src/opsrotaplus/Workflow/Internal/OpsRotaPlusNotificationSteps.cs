// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Implements the e-mail, SMS, phone call and push steps over the notification services.
/// </summary>
/// <remarks>
/// <para>
/// A send looks the address up from the user id inside the step. It answers <see langword="false"/> or
/// <see langword="null"/>, which means not sent, without calling the service when there is no user or address, and
/// passes the same answers of a service on.
/// </para>
/// <para>
/// A channel without a registered service fails with an <see cref="InvalidOperationException"/> that names it. An
/// exception of a service or of the contact resolver is replaced by a <see cref="NotificationFailedException"/>.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class OpsRotaPlusNotificationSteps(
	IServiceProvider services,
	IOpsRotaPlusContactResolver contacts,
	IOptions<OpsRotaPlusStepsOptions> options) :
	IOpsRotaPlusEmailNotificationSteps,
	IOpsRotaPlusSmsNotificationSteps,
	IOpsRotaPlusSmsStatusSteps,
	IOpsRotaPlusPhoneCallNotificationSteps,
	IOpsRotaPlusPushNotificationSteps
{
	private readonly OpsRotaPlusStepsOptions _options = options.Value;

	/// <inheritdoc/>
	public Task<bool> SendEmailAsync(Guid userId, MaskedText subject, MaskedText body, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(subject);
		ArgumentNullException.ThrowIfNull(body);

		return SendAsync<IOpsRotaPlusEmailNotificationService, bool>(
			NotificationType.Email,
			_options.EmailServiceKey,
			userId,
			(service, address) => service.SendEmailAsync(address, subject.Value, body.Value, cancellationToken),
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<string?> SendSmsAsync(Guid userId, MaskedText message, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(message);

		return SendAsync<IOpsRotaPlusSmsNotificationService, string?>(
			NotificationType.Sms,
			_options.SmsServiceKey,
			userId,
			(service, address) => service.SendSmsAsync(address, message.Value, cancellationToken),
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<SmsStatus> GetSmsStatusAsync(string smsId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(smsId);
		IOpsRotaPlusSmsStatusService service = Service<IOpsRotaPlusSmsStatusService>(NotificationType.Sms, _options.SmsServiceKey);

		return CallProviderAsync(NotificationType.Sms, service, $"message {smsId}", () => service.GetSmsStatusAsync(smsId, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<string?> MakePhoneCallAsync(Guid userId, MaskedText message, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(message);

		return SendAsync<IOpsRotaPlusPhoneCallNotificationService, string?>(
			NotificationType.PhoneCall,
			_options.PhoneCallServiceKey,
			userId,
			(service, address) => service.MakePhoneCallAsync(address, message.Value, cancellationToken),
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<PhoneCallStatus> GetPhoneCallStatusAsync(string callId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(callId);
		IOpsRotaPlusPhoneCallNotificationService service = Service<IOpsRotaPlusPhoneCallNotificationService>(NotificationType.PhoneCall, _options.PhoneCallServiceKey);

		return CallProviderAsync(NotificationType.PhoneCall, service, $"call {callId}", () => service.GetPhoneCallStatusAsync(callId, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<bool> SendPushNotificationAsync(Guid userId, MaskedText message, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(message);

		return SendAsync<IOpsRotaPlusPushNotificationService, bool>(
			NotificationType.PushNotification,
			_options.PushServiceKey,
			userId,
			(service, address) => service.SendPushNotificationAsync(address, message.Value, cancellationToken),
			cancellationToken);
	}

	private static Task<TResult> CallProviderAsync<TResult>(
		NotificationType channel,
		object service,
		string subject,
		Func<Task<TResult>> call,
		CancellationToken cancellationToken)
		=> NotificationCall.RunAsync($"{channel} provider {service.GetType().Name}", subject, call, cancellationToken);

	private TService Service<TService>(NotificationType channel, string? serviceKey)
		where TService : class
		=> services.GetKeyedService<TService>(serviceKey)
			?? throw new InvalidOperationException($"No service is registered for the {channel} channel.");

	// A default answer, false or null, is what the step contracts define as not sent.
	private async Task<TResult?> SendAsync<TService, TResult>(
		NotificationType channel,
		string? serviceKey,
		Guid userId,
		Func<TService, string, Task<TResult>> send,
		CancellationToken cancellationToken)
		where TService : class
	{
		TService service = Service<TService>(channel, serviceKey);
		string? address = await NotificationCall.RunAsync(
			$"{channel} contact resolver {contacts.GetType().Name}",
			$"user {userId}",
			() => contacts.ResolveUserAddressAsync(userId, channel, cancellationToken),
			cancellationToken).ConfigureAwait(false);

		return address is null
			? default
			: await CallProviderAsync(channel, service, $"user {userId}", () => send(service, address), cancellationToken).ConfigureAwait(false);
	}
}
