// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusPhoneCallNotificationService"/> using Twilio programmable voice API.
/// </summary>
/// <param name="twilioRestClient">The Twilio REST client for API operations.</param>
/// <param name="twilioOptions">Twilio configuration options including sender phone number.</param>
/// <param name="logger">Logger for diagnostics and error reporting; may be <see langword="null"/>.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// Supports asynchronous call initiation and status tracking with E.164 phone number validation. Maps Twilio call status to domain-specific enums. Thread-safe. A cancelled token stops the wait for Twilio, but does not abort a request already made.
/// </remarks>
/// <example>
/// <code>
/// var callId = await service.MakePhoneCallAsync(&quot;+1234567890&quot;, &quot;Hello!&quot;);
/// var status = await service.GetPhoneCallStatusAsync(callId);
/// </code>
/// </example>
/// <seealso cref="IOpsRotaPlusPhoneCallNotificationService"/>
/// <seealso cref="OpsRotaPlusTwilioOptions"/>
/// <seealso href="https://www.twilio.com/docs/voice/api/call-resource"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusPhoneCallNotificationService, so it is not actually unused.")]
internal sealed partial class OpsRotaPlusPhoneCallNotificationService(
	ITwilioRestClient twilioRestClient,
	OpsRotaPlusTwilioOptions twilioOptions,
	ILogger<OpsRotaPlusPhoneCallNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusPhoneCallNotificationService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	#region Private
	// E.164 phone number regex
	/// <summary>
	/// Returns the source-generated regular expression for validating E.164 phone numbers.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This regex enforces the E.164 international phone number format, which requires a leading plus sign followed by 10 to 15 digits.
	/// </para>
	/// <para>
	/// <list type="bullet">
	///   <item>Used to validate input for <see cref="MakePhoneCallAsync"/> and ensure compliance with Twilio API requirements.</item>
	///   <item>The regex is source generated and thread safe.</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <returns>A <see cref="Regex"/> instance for E.164 phone number validation.</returns>
	[GeneratedRegex(@"^\+\d{10,15}$")]
	private partial Regex GetPhoneNumberRegex();
	#endregion Private

	/// <summary>
	/// Wraps a plain-text message in a TwiML <c>Say</c> verb.
	/// </summary>
	/// <param name="message">The text to speak. Markup in it is escaped, never interpreted as TwiML.</param>
	/// <returns>A <c>&lt;Response&gt;&lt;Say&gt;...&lt;/Say&gt;&lt;/Response&gt;</c> document with <paramref name="message"/> as the escaped text of the single <c>Say</c> verb.</returns>
	/// <remarks>
	/// Twilio reads the <c>twiml</c> parameter as instructions, so passing the message through verbatim would let any
	/// markup in it add verbs such as <c>Redirect</c> or <c>Dial</c> to the call.
	/// </remarks>
	private static string CreateTwiml(string message)
		=> new XElement("Response", new XElement("Say", message)).ToString(SaveOptions.DisableFormatting);

	/// <summary>
	/// Retrieves the current status of a previously initiated phone call by its call ID.
	/// </summary>
	/// <param name="callId">The unique identifier of the phone call to query.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="PhoneCallStatus"/> of the call.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="callId"/> is null or empty.</exception>
	/// <exception cref="Twilio.Exceptions.ApiException">Thrown if the Twilio API answers with an error.</exception>
	/// <exception cref="OperationCanceledException">Thrown if <paramref name="cancellationToken"/> is cancelled.</exception>
	/// <remarks>
	/// This method allows consumers to track the lifecycle and outcome of phone calls initiated via <see cref="MakePhoneCallAsync"/>.
	/// Status values are mapped from Twilio's API to domain enums. Errors are logged and rethrown for upstream handling.
	/// <para>Cancelling stops the wait: the Twilio SDK call takes no <see cref="CancellationToken"/>, so a request already made is not aborted.</para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var status = await service.GetPhoneCallStatusAsync(callId);
	/// </code>
	/// </example>
	/// <seealso cref="PhoneCallStatus"/>
	/// <seealso href="https://www.twilio.com/docs/voice/api/call-resource#call-status-values"/>
	public async Task<PhoneCallStatus> GetPhoneCallStatusAsync(string callId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(callId);

		cancellationToken.ThrowIfCancellationRequested();

		try
		{
			CallResource call = await CallResource.FetchAsync(pathSid: callId, client: twilioRestClient).WaitAsync(cancellationToken).ConfigureAwait(false);

			if (call.Status == CallResource.StatusEnum.Queued)
			{
				return PhoneCallStatus.Queued;
			}
			else if (call.Status == CallResource.StatusEnum.Ringing)
			{
				return PhoneCallStatus.Ringing;
			}
			else if (call.Status == CallResource.StatusEnum.InProgress)
			{
				return PhoneCallStatus.InProgress;
			}
			else if (call.Status == CallResource.StatusEnum.Completed)
			{
				return PhoneCallStatus.Completed;
			}
			else if (call.Status == CallResource.StatusEnum.Failed)
			{
				return PhoneCallStatus.Failed;
			}
			else if (call.Status == CallResource.StatusEnum.Busy)
			{
				return PhoneCallStatus.Busy;
			}
			else if (call.Status == CallResource.StatusEnum.NoAnswer)
			{
				return PhoneCallStatus.NoAnswer;
			}
			else if (call.Status == CallResource.StatusEnum.Canceled)
			{
				return PhoneCallStatus.Cancelled;
			}
			else
			{
				return PhoneCallStatus.Unknown;
			}
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error fetching phone call status for Call ID: {callId}", ex);
			throw;
		}
	}

	/// <summary>
	/// Initiates a phone call asynchronously to the specified phone number with a message.
	/// </summary>
	/// <param name="phoneNumber">The recipient's phone number in E.164 format (e.g., <c>+1234567890</c>).</param>
	/// <param name="message">The message to be delivered during the call.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a string representing the unique call ID for status tracking, or <c>null</c> if the call failed or was cancelled.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="phoneNumber"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="FormatException">Thrown if <paramref name="phoneNumber"/> is not in a valid format.</exception>
	/// <exception cref="Twilio.Exceptions.ApiException">Thrown if the Twilio API answers with an error.</exception>
	/// <exception cref="OperationCanceledException">Thrown if <paramref name="cancellationToken"/> is cancelled.</exception>
	/// <remarks>
	/// The returned call ID can be used to query the status of the call using <see cref="GetPhoneCallStatusAsync"/>.
	/// Errors are logged and rethrown for upstream handling. Cancelling stops the wait: the Twilio SDK call takes no <see cref="CancellationToken"/>, so a request already made is not aborted and the call may still be placed.
	/// </remarks>
	/// <example>
	/// <code>
	/// var callId = await service.MakePhoneCallAsync(&quot;+1234567890&quot;, &quot;Your appointment is scheduled.&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="GetPhoneCallStatusAsync"/>
	/// <seealso href="https://www.twilio.com/docs/voice/api/call-resource#create-a-call"/>
	public async Task<string?> MakePhoneCallAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumber);
		ArgumentException.ThrowIfNullOrWhiteSpace(message);

		// Validate phone number format (basic check)
		if (!GetPhoneNumberRegex().IsMatch(phoneNumber))
		{
			throw new FormatException("Phone number must be in E.164 format (e.g., +1234567890).");
		}

		cancellationToken.ThrowIfCancellationRequested();

		return await OpsRotaPlusTelemetry.MeasureAsync(
			OpsRotaPlusTelemetry.Channels.PHONE_CALL,
			OpsRotaPlusTelemetry.Providers.TWILIO,
			() => MakePhoneCallCoreAsync(phoneNumber, message, cancellationToken),
			static id => id is not null).ConfigureAwait(false);
	}

	private async Task<string?> MakePhoneCallCoreAsync(string phoneNumber, string message, CancellationToken cancellationToken)
	{
		try
		{
			CallResource call = await CallResource.CreateAsync(
				to: new PhoneNumber(phoneNumber),
				from: new PhoneNumber(twilioOptions.FromPhoneNumber),
				twiml: new Twiml(CreateTwiml(message)),
				client: twilioRestClient
			).WaitAsync(cancellationToken).ConfigureAwait(false);

			if (call.Status == CallResource.StatusEnum.Failed || call.Status == CallResource.StatusEnum.Canceled)
			{
				logger?.LogPhoneCallFailed(_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber), call.Status.ToString());
				return null;
			}

			return call.Sid;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error making phone call to {_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber)}", ex);
			throw;
		}
	}
}
