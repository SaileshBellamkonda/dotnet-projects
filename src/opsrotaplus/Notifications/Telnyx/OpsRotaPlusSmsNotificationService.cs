// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusSmsNotificationService"/> using the Telnyx Messaging API for SMS delivery and
/// status tracking.
/// </summary>
/// <param name="messageService">The Telnyx message service client for REST operations.</param>
/// <param name="telnyxOptions">Validated Telnyx configuration options, including sender phone number.</param>
/// <param name="logger">Logger for diagnostics and error reporting.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// Validates E.164 phone numbers, maps Telnyx's <c>to[].status</c> to domain enums, and provides comprehensive
/// error handling. Thread-safe and supports cancellation tokens.
/// </remarks>
/// <example>
/// <code>
/// var status = await service.GetSmsStatusAsync(smsId);
/// </code>
/// </example>
/// <seealso cref="OpsRotaPlusTelnyxOptions"/>
/// <seealso cref="IOpsRotaPlusSmsNotificationService"/>
/// <seealso href="https://developers.telnyx.com/api/messaging/send-message"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusSmsNotificationService, so it is not actually unused.")]
internal sealed partial class OpsRotaPlusSmsNotificationService(
	MessageService messageService,
	OpsRotaPlusTelnyxOptions telnyxOptions,
	ILogger<OpsRotaPlusSmsNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusSmsNotificationService, IOpsRotaPlusSmsStatusService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	#region Private
	/// <summary>
	/// Returns the source-generated regular expression for validating E.164 phone numbers.
	/// </summary>
	/// <returns>The <see cref="Regex"/> for E.164 phone number validation.</returns>
	[GeneratedRegex(@"^\+\d{10,15}$")]
	private partial Regex GetPhoneNumberRegex();
	#endregion Private

	/// <summary>
	/// Retrieves the current status of a previously sent SMS message by its message ID.
	/// </summary>
	/// <param name="smsId">The Telnyx message ID as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="SmsStatus"/> of the message.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="smsId"/> is null or empty.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the message ID does not correspond to a known SMS or status cannot be retrieved.</exception>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	/// <example>
	/// <code>
	/// var status = await service.GetSmsStatusAsync(smsId);
	/// </code>
	/// </example>
	/// <seealso cref="SmsStatus"/>
	/// <seealso href="https://developers.telnyx.com/api/messaging/get-message"/>
	public async Task<SmsStatus> GetSmsStatusAsync(string smsId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(smsId);

		try
		{
			OutboundMessage message = await messageService.GetAsync(smsId, cancellationToken: cancellationToken).ConfigureAwait(false);

			OutboundMessageTo.StatusEnum? status = message.To is { Count: > 0 } recipients ? recipients[0].Status : null;

			return status switch
			{
				OutboundMessageTo.StatusEnum.QueuedEnum => SmsStatus.Queued,
				OutboundMessageTo.StatusEnum.SendingEnum => SmsStatus.Sending,
				OutboundMessageTo.StatusEnum.SentEnum => SmsStatus.Sent,
				OutboundMessageTo.StatusEnum.DeliveredEnum => SmsStatus.Delivered,
				OutboundMessageTo.StatusEnum.SendingFailedEnum => SmsStatus.Failed,
				OutboundMessageTo.StatusEnum.DeliveryFailedEnum => SmsStatus.Undelivered,
				OutboundMessageTo.StatusEnum.DeliveryUnconfirmedEnum => SmsStatus.Unknown,
				_ => SmsStatus.Unknown,
			};
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error fetching SMS status for SMS ID: {smsId}", ex);
			throw;
		}
	}

	/// <summary>
	/// Sends an SMS message asynchronously to the specified phone number.
	/// </summary>
	/// <param name="phoneNumber">The recipient's phone number in E.164 format (e.g., <c>+1234567890</c>).</param>
	/// <param name="message">The SMS message content as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a string representing the Telnyx message ID for status tracking, or <c>null</c> if the SMS failed or was cancelled.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="phoneNumber"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="FormatException">Thrown if <paramref name="phoneNumber"/> is not in a valid format.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the SMS cannot be sent due to Telnyx API errors.</exception>
	/// <remarks>
	/// The returned message ID can be used to check SMS delivery status using <see cref="GetSmsStatusAsync"/>.
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var smsId = await service.SendSmsAsync(&quot;+1234567890&quot;, &quot;Hello!&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="GetSmsStatusAsync"/>
	/// <seealso href="https://developers.telnyx.com/api/messaging/send-message"/>
	public async Task<string?> SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumber);
		ArgumentException.ThrowIfNullOrWhiteSpace(message);

		if (!GetPhoneNumberRegex().IsMatch(phoneNumber))
		{
			throw new FormatException("Phone number must be in E.164 format (e.g., +1234567890).");
		}

		return await OpsRotaPlusTelemetry.MeasureAsync(
			OpsRotaPlusTelemetry.Channels.SMS,
			OpsRotaPlusTelemetry.Providers.TELNYX,
			() => SendSmsCoreAsync(phoneNumber, message, cancellationToken),
			static id => id is not null).ConfigureAwait(false);
	}

	private async Task<string?> SendSmsCoreAsync(string phoneNumber, string message, CancellationToken cancellationToken)
	{
		try
		{
			NewMessage newMessage = new()
			{
				From = telnyxOptions.FromPhoneNumber,
				To = phoneNumber,
				Text = message,
			};

			OutboundMessage sms = await messageService.CreateAsync(newMessage, cancellationToken: cancellationToken).ConfigureAwait(false);

			string? smsId = sms.Id?.ToString();

			if (smsId is null)
			{
				logger?.LogSmsFailed(_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber), "NoMessageIdReturned");
				return null;
			}

			return smsId;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error sending SMS to {_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber)}", ex);
			throw;
		}
	}
}
