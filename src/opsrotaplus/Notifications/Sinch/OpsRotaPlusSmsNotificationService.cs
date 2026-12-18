// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusSmsNotificationService"/> using the Sinch SMS API.
/// </summary>
/// <param name="sinchClient">The Sinch client, authenticated with <see cref="OpsRotaPlusSinchOptions"/>'s account-level credentials.</param>
/// <param name="sinchOptions">Validated Sinch configuration options, including the sender phone number.</param>
/// <param name="logger">Logger for diagnostics and error reporting; may be <see langword="null"/>.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// Validates E.164 phone numbers and sends via a single-recipient batch (<see cref="SendTextBatchRequest"/>) - the
/// Sinch SMS API has no bare, non-batch "send one message" endpoint.
/// </para>
/// <para>
/// Unlike Vonage, which has no way to query SMS status at all, Sinch genuinely supports it:
/// <see cref="GetSmsStatusAsync"/> retrieves the batch's delivery report and reads its single status entry - since
/// every batch this class creates targets exactly one recipient, the batch-level report correctly reflects that
/// one message's status, even though the API itself is phrased in terms of batches, not individual messages.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var smsId = await service.SendSmsAsync(&quot;+1234567890&quot;, &quot;Hello!&quot;);
/// var status = await service.GetSmsStatusAsync(smsId);
/// </code>
/// </example>
/// <seealso cref="OpsRotaPlusSinchOptions"/>
/// <seealso cref="IOpsRotaPlusSmsNotificationService"/>
/// <seealso href="https://developers.sinch.com/docs/sms/sdks/dotnet/syntax-reference"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusSmsNotificationService, so it is not actually unused.")]
internal sealed partial class OpsRotaPlusSmsNotificationService(
	ISinchClient sinchClient,
	OpsRotaPlusSinchOptions sinchOptions,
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
	/// Retrieves the current delivery status of a previously sent SMS message by its batch ID.
	/// </summary>
	/// <param name="smsId">The Sinch batch ID of the SMS message to query, as returned by <see cref="SendSmsAsync"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="SmsStatus"/> of the message.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="smsId"/> is null or empty.</exception>
	/// <remarks>
	/// Status values are mapped from Sinch's delivery report status codes to domain enums. If the batch has no
	/// status entry yet (not yet processed), returns <see cref="SmsStatus.Unknown"/>. Errors are logged and
	/// rethrown for upstream handling.
	/// </remarks>
	/// <example>
	/// <code>
	/// var status = await service.GetSmsStatusAsync(batchId);
	/// </code>
	/// </example>
	/// <seealso cref="SmsStatus"/>
	/// <seealso href="https://developers.sinch.com/docs/sms/api-reference/sms/tag/Delivery-reports/"/>
	public async Task<SmsStatus> GetSmsStatusAsync(string smsId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(smsId);

		try
		{
			GetDeliveryReportResponse response = await sinchClient.Sms.DeliveryReports.Get(
				new GetDeliveryReportRequest { BatchId = smsId }, cancellationToken).ConfigureAwait(false);

			DeliveryReportStatusVerbose? statusEntry = response.Statuses?.FirstOrDefault();

			return statusEntry?.Status?.Value switch
			{
				"Queued" => SmsStatus.Queued,
				"Dispatched" => SmsStatus.Sent,
				"Aborted" => SmsStatus.Cancelled,
				"Rejected" => SmsStatus.Failed,
				"Deleted" => SmsStatus.Undelivered,
				"Delivered" => SmsStatus.Delivered,
				"Failed" => SmsStatus.Failed,
				"Expired" => SmsStatus.Undelivered,
				_ => SmsStatus.Unknown,
			};
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error fetching SMS status for Batch ID: {smsId}", ex);
			throw;
		}
	}

	/// <summary>
	/// Sends an SMS message asynchronously to the specified phone number.
	/// </summary>
	/// <param name="phoneNumber">The recipient's phone number in E.164 format (e.g., <c>+1234567890</c>).</param>
	/// <param name="message">The SMS message content as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a string representing the Sinch batch ID for status queries and audit/correlation, or <c>null</c> if the SMS failed.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="phoneNumber"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="FormatException">Thrown if <paramref name="phoneNumber"/> is not in a valid format.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the SMS cannot be sent due to Sinch API errors.</exception>
	/// <remarks>
	/// The returned batch ID resolves via <see cref="GetSmsStatusAsync"/> - see the class remarks.
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var smsId = await service.SendSmsAsync(&quot;+1234567890&quot;, &quot;Hello!&quot;);
	/// </code>
	/// </example>
	/// <seealso href="https://developers.sinch.com/docs/sms/sdks/dotnet/syntax-reference"/>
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
			OpsRotaPlusTelemetry.Providers.SINCH,
			() => SendSmsCoreAsync(phoneNumber, message, cancellationToken),
			static id => id is not null).ConfigureAwait(false);
	}

	private async Task<string?> SendSmsCoreAsync(string phoneNumber, string message, CancellationToken cancellationToken)
	{
		try
		{
			SendTextBatchRequest request = new()
			{
				To = [phoneNumber],
				From = sinchOptions.FromPhoneNumber,
				Body = message,
			};

			IBatch batch = await sinchClient.Sms.Batches.Send(request, cancellationToken).ConfigureAwait(false);

			if (string.IsNullOrEmpty(batch.Id))
			{
				logger?.LogSmsFailed(_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber), "NoBatchIdReturned");
				return null;
			}

			return batch.Id;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error sending SMS to {_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber)}", ex);
			throw;
		}
	}
}
