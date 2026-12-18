// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusSmsNotificationService"/> using the Twilio REST API for SMS delivery and status tracking.
/// </summary>
/// <param name="twilioRestClient">The Twilio REST client for API operations.</param>
/// <param name="twilioOptions">Validated Twilio configuration options, including sender phone number.</param>
/// <param name="logger">Logger for diagnostics and error reporting.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// This class validates E.164 phone numbers, maps Twilio status to domain enums, and provides comprehensive error handling. It is thread-safe. A cancelled token stops the wait for Twilio, but does not abort a request already made.
/// </para>
/// <para>
/// Integration notes:
/// <list type="bullet">
///   <item>Instantiated via dependency injection in production environments.</item>
///   <item>Requires valid Twilio credentials and configuration options.</item>
///   <item>Implements <see cref="IOpsRotaPlusSmsNotificationService"/> for domain-level abstraction.</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var status = await service.GetSmsStatusAsync(smsId);
/// </code>
/// </example>
/// <seealso cref="OpsRotaPlusTwilioOptions"/>
/// <seealso cref="IOpsRotaPlusSmsNotificationService"/>
/// <seealso href="https://www.twilio.com/docs/sms/api/message-resource"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusSmsNotificationService, so it is not actually unused.")]
internal sealed partial class OpsRotaPlusSmsNotificationService(
	ITwilioRestClient twilioRestClient,
	OpsRotaPlusTwilioOptions twilioOptions,
	ILogger<OpsRotaPlusSmsNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusSmsNotificationService, IOpsRotaPlusSmsStatusService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	#region Private
	/// <summary>
	/// Returns the source-generated regular expression for validating E.164 phone numbers.
	/// </summary>
	/// <remarks>
	/// Used internally to ensure phone numbers conform to the E.164 format required by Twilio.
	/// </remarks>
	/// <returns>The <see cref="Regex"/> for E.164 phone number validation.</returns>
	[GeneratedRegex(@"^\+\d{10,15}$")]
	private partial Regex GetPhoneNumberRegex();
	#endregion Private

	/// <summary>
	/// Retrieves the current status of a previously sent SMS message by its message ID.
	/// </summary>
	/// <param name="smsId">The SMS message ID as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="SmsStatus"/> of the message.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="smsId"/> is null or empty.</exception>
	/// <exception cref="Twilio.Exceptions.ApiException">Thrown if the Twilio API answers with an error.</exception>
	/// <exception cref="OperationCanceledException">Thrown if <paramref name="cancellationToken"/> is cancelled.</exception>
	/// <remarks>
	/// This method allows consumers to track the lifecycle and outcome of SMS messages sent via <see cref="SendSmsAsync"/>.
	/// Status values are mapped from Twilio's API to domain enums.
	/// <para>
	/// This method is asynchronous. Cancelling stops the wait: the Twilio SDK call takes no <see cref="CancellationToken"/>, so a request already made is not aborted.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var status = await service.GetSmsStatusAsync(smsId);
	/// </code>
	/// </example>
	/// <seealso cref="SmsStatus"/>
	/// <seealso href="https://www.twilio.com/docs/sms/api/message-resource#message-status-values"/>
	public async Task<SmsStatus> GetSmsStatusAsync(string smsId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(smsId);
		cancellationToken.ThrowIfCancellationRequested();

		try
		{
			MessageResource message = await MessageResource.FetchAsync(smsId, client: twilioRestClient).WaitAsync(cancellationToken).ConfigureAwait(false);

			if (message.Status == MessageResource.StatusEnum.Queued)
			{
				return SmsStatus.Queued;
			}
			else if (message.Status == MessageResource.StatusEnum.Sending)
			{
				return SmsStatus.Sending;
			}
			else if (message.Status == MessageResource.StatusEnum.Sent)
			{
				return SmsStatus.Sent;
			}
			else if (message.Status == MessageResource.StatusEnum.Delivered)
			{
				return SmsStatus.Delivered;
			}
			else if (message.Status == MessageResource.StatusEnum.PartiallyDelivered)
			{
				return SmsStatus.PartiallyDelivered;
			}
			else if (message.Status == MessageResource.StatusEnum.Undelivered)
			{
				return SmsStatus.Undelivered;
			}
			else if (message.Status == MessageResource.StatusEnum.Failed)
			{
				return SmsStatus.Failed;
			}
			else if (message.Status == MessageResource.StatusEnum.Canceled)
			{
				return SmsStatus.Cancelled;
			}
			else
			{
				return SmsStatus.Unknown;
			}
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
	/// <returns>A <see cref="Task{TResult}"/> that returns a string representing the SMS message ID for status tracking, or <c>null</c> if the SMS failed or was cancelled.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="phoneNumber"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="FormatException">Thrown if <paramref name="phoneNumber"/> is not in a valid format.</exception>
	/// <exception cref="Twilio.Exceptions.ApiException">Thrown if the Twilio API answers with an error.</exception>
	/// <exception cref="OperationCanceledException">Thrown if <paramref name="cancellationToken"/> is cancelled.</exception>
	/// <remarks>
	/// The returned message ID can be used to check SMS delivery status using <see cref="GetSmsStatusAsync"/>.
	/// <para>
	/// This method is asynchronous. Cancelling stops the wait: the Twilio SDK call takes no <see cref="CancellationToken"/>, so a request already made is not aborted and the message may still be sent.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var smsId = await service.SendSmsAsync(&quot;+1234567890&quot;, &quot;Hello!&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="GetSmsStatusAsync"/>
	/// <seealso href="https://www.twilio.com/docs/sms/api/message-resource#create-a-message"/>
	public async Task<string?> SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumber);
		ArgumentException.ThrowIfNullOrWhiteSpace(message);

		if (!GetPhoneNumberRegex().IsMatch(phoneNumber))
		{
			throw new FormatException("Phone number must be in E.164 format (e.g., +1234567890).");
		}

		cancellationToken.ThrowIfCancellationRequested();

		return await OpsRotaPlusTelemetry.MeasureAsync(
			OpsRotaPlusTelemetry.Channels.SMS,
			OpsRotaPlusTelemetry.Providers.TWILIO,
			() => SendSmsCoreAsync(phoneNumber, message, cancellationToken),
			static id => id is not null).ConfigureAwait(false);
	}

	private async Task<string?> SendSmsCoreAsync(string phoneNumber, string message, CancellationToken cancellationToken)
	{
		try
		{
			MessageResource sms = await MessageResource.CreateAsync(
				to: new PhoneNumber(phoneNumber),
				from: new PhoneNumber(twilioOptions.FromPhoneNumber),
				body: message,
				client: twilioRestClient
			).WaitAsync(cancellationToken).ConfigureAwait(false);

			if (sms.Status == MessageResource.StatusEnum.Failed || sms.Status == MessageResource.StatusEnum.Canceled)
			{
				logger?.LogSmsFailed(_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber), sms.Status.ToString());
				return null;
			}

			return sms.Sid;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error sending SMS to {_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber)}", ex);
			throw;
		}
	}
}
