// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusSmsNotificationService"/> using the Vonage SMS API.
/// </summary>
/// <param name="vonageClient">The Vonage client, authenticated via Basic auth (<see cref="OpsRotaPlusVonageOptions.ApiKey"/>/<see cref="OpsRotaPlusVonageOptions.ApiSecret"/>) for SMS operations only.</param>
/// <param name="vonageOptions">Validated Vonage configuration options, including sender phone number.</param>
/// <param name="logger">Logger for diagnostics and error reporting.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// Validates E.164 phone numbers and maps Vonage's synchronous send-time <c>status</c> code to domain enums.
/// </para>
/// <para>
/// <b>Vonage platform limitation, not a bug in this class:</b> neither the classic SMS API nor the newer
/// omni-channel Messages API expose a "retrieve message status by ID" endpoint in the Vonage .NET SDK - confirmed
/// by inspecting <c>ISmsClient</c> and <c>IMessagesClient</c> directly, neither declares one. Delivery status
/// beyond the synchronous send-time verdict arrives solely via a delivery-receipt webhook, which this
/// webhook-receiver-less notification-channel library has no way to observe. <see cref="GetSmsStatusAsync"/>
/// therefore always throws <see cref="NotSupportedException"/> rather than silently returning
/// <see cref="SmsStatus.Unknown"/> forever, which would misleadingly imply a query was attempted.
/// </para>
/// <para>
/// <b>A request cannot be aborted</b>: <c>ISmsClient.SendAnSmsAsync</c> accepts no <see cref="CancellationToken"/>, so a
/// cancelled token stops the message from being sent or stops the wait for <see cref="SendSmsAsync"/>, but does not abort
/// a request already made.
/// </para>
/// </remarks>
/// <seealso cref="OpsRotaPlusVonageOptions"/>
/// <seealso cref="IOpsRotaPlusSmsNotificationService"/>
/// <seealso href="https://developer.vonage.com/en/messaging/sms/overview"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusSmsNotificationService, so it is not actually unused.")]
internal sealed partial class OpsRotaPlusSmsNotificationService(
	VonageClient vonageClient,
	OpsRotaPlusVonageOptions vonageOptions,
	ILogger<OpsRotaPlusSmsNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusSmsNotificationService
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
	/// Always throws: the Vonage SMS API has no endpoint to retrieve a message's delivery status by ID.
	/// </summary>
	/// <param name="smsId">The Vonage message ID as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>Never returns.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="smsId"/> is null or empty.</exception>
	/// <exception cref="NotSupportedException">Always thrown. See the class remarks for why.</exception>
	/// <seealso cref="SmsStatus"/>
	public Task<SmsStatus> GetSmsStatusAsync(string smsId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(smsId);

		throw new NotSupportedException(
			"The Vonage SMS API has no endpoint to query a message's delivery status by ID. Status updates arrive only via a delivery-receipt webhook.");
	}

	/// <summary>
	/// Sends an SMS message asynchronously to the specified phone number.
	/// </summary>
	/// <param name="phoneNumber">The recipient's phone number in E.164 format (e.g., <c>+1234567890</c>).</param>
	/// <param name="message">The SMS message content as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a string representing the Vonage message ID for audit/correlation, or <c>null</c> if the SMS failed.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="phoneNumber"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="FormatException">Thrown if <paramref name="phoneNumber"/> is not in a valid format.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the SMS cannot be sent due to Vonage API errors.</exception>
	/// <exception cref="OperationCanceledException">Thrown if <paramref name="cancellationToken"/> is cancelled.</exception>
	/// <remarks>
	/// The returned message ID cannot be used with <see cref="GetSmsStatusAsync"/> - see the class remarks. It is
	/// returned for audit/correlation purposes only.
	/// <para>
	/// This method is asynchronous. Cancelling stops the wait: the Vonage SDK call takes no <see cref="CancellationToken"/>, so a request already made is not aborted and the message may still be sent.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var smsId = await service.SendSmsAsync(&quot;+1234567890&quot;, &quot;Hello!&quot;);
	/// </code>
	/// </example>
	/// <seealso href="https://developer.vonage.com/en/messaging/sms/code-snippets/send-an-sms"/>
	public async Task<string?> SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumber);
		ArgumentException.ThrowIfNullOrWhiteSpace(message);

		if (!GetPhoneNumberRegex().IsMatch(phoneNumber))
		{
			throw new FormatException("Phone number must be in E.164 format (e.g., +1234567890).");
		}

		cancellationToken.ThrowIfCancellationRequested();

		try
		{
			SendSmsRequest request = new()
			{
				From = vonageOptions.FromPhoneNumber,
				To = phoneNumber,
				Text = message,
			};

			SendSmsResponse response = await vonageClient.SmsClient.SendAnSmsAsync(request).WaitAsync(cancellationToken).ConfigureAwait(false);

			SmsResponseMessage? result = response.Messages is { Length: > 0 } messages ? messages[0] : null;

			if (result is null || result.StatusCode != SmsStatusCode.Success)
			{
				logger?.LogSmsFailed(_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber), result?.Status ?? "NoMessageReturned");
				return null;
			}

			return result.MessageId;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error sending SMS to {_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber)}", ex);
			throw;
		}
	}
}
