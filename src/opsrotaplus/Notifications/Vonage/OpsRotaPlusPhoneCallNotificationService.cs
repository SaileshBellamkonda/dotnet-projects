// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusPhoneCallNotificationService"/> using the Vonage Voice API.
/// </summary>
/// <param name="vonageClient">The Vonage client, authenticated via JWT (<see cref="OpsRotaPlusVonageOptions.ApplicationId"/>/<see cref="OpsRotaPlusVonageOptions.ApplicationPrivateKey"/>) for Voice operations only.</param>
/// <param name="vonageOptions">Vonage configuration options including sender phone number.</param>
/// <param name="logger">Logger for diagnostics and error reporting; may be <see langword="null"/>.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// Unlike Plivo and Telnyx, Vonage's Voice API accepts an inline NCCO (<see cref="Ncco"/>) directly on the call
/// creation request - a <see cref="TalkAction"/> speaks <c>message</c>[see
/// <see cref="MakePhoneCallAsync"/>] the moment the call is answered, with no caller-hosted webhook needed to
/// orchestrate it (matching Twilio's inline-markup precedent, not Plivo's/Telnyx's answer-URL delegation).
/// </para>
/// <para>
/// Vonage's Voice API is also the only one of the four vendors in this family whose call status query
/// (<c>GetCallAsync</c>) is both addressed by the same id <c>CreateCallAsync</c> returns <b>and</b> reports a
/// genuine multi-value status string (<c>started</c>/<c>ringing</c>/<c>answered</c>/<c>completed</c>/<c>busy</c>/
/// <c>failed</c>/<c>rejected</c>/<c>unanswered</c>/<c>cancelled</c>/<c>timeout</c>/<c>machine</c>) rather than a
/// boolean or a request/call id split - no platform caveat to document here.
/// </para>
/// <para>
/// <b>A request cannot be aborted</b>: <c>IVoiceClient.CreateCallAsync</c>/<c>GetCallAsync</c> accept no
/// <see cref="CancellationToken"/>, so a cancelled token stops the call from being made or stops the wait for it, but does
/// not abort a request already made.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var callId = await service.MakePhoneCallAsync(&quot;+1234567890&quot;, &quot;Hello!&quot;);
/// var status = await service.GetPhoneCallStatusAsync(callId);
/// </code>
/// </example>
/// <seealso cref="IOpsRotaPlusPhoneCallNotificationService"/>
/// <seealso cref="OpsRotaPlusVonageOptions"/>
/// <seealso href="https://developer.vonage.com/en/voice/voice-api/overview"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusPhoneCallNotificationService, so it is not actually unused.")]
internal sealed partial class OpsRotaPlusPhoneCallNotificationService(
	VonageClient vonageClient,
	OpsRotaPlusVonageOptions vonageOptions,
	ILogger<OpsRotaPlusPhoneCallNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusPhoneCallNotificationService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	#region Private
	/// <summary>
	/// Returns the source-generated regular expression for validating E.164 phone numbers.
	/// </summary>
	/// <returns>A <see cref="Regex"/> instance for E.164 phone number validation.</returns>
	[GeneratedRegex(@"^\+\d{10,15}$")]
	private partial Regex GetPhoneNumberRegex();
	#endregion Private

	/// <summary>
	/// Retrieves the current status of a previously initiated phone call by its call UUID.
	/// </summary>
	/// <param name="callId">The Vonage call <c>uuid</c> of the phone call to query, as returned by <see cref="MakePhoneCallAsync"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="PhoneCallStatus"/> of the call.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="callId"/> is null or empty.</exception>
	/// <exception cref="OperationCanceledException">Thrown if <paramref name="cancellationToken"/> is cancelled.</exception>
	/// <remarks>
	/// Status values are mapped from Vonage's <c>status</c> string to domain enums. Errors are logged and
	/// rethrown for upstream handling.
	/// <para>Cancelling stops the wait: the Vonage SDK call takes no <see cref="CancellationToken"/>, so a request already made is not aborted.</para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var status = await service.GetPhoneCallStatusAsync(callUuid);
	/// </code>
	/// </example>
	/// <seealso cref="PhoneCallStatus"/>
	/// <seealso href="https://developer.vonage.com/en/api/voice#getCall"/>
	public async Task<PhoneCallStatus> GetPhoneCallStatusAsync(string callId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(callId);

		cancellationToken.ThrowIfCancellationRequested();

		try
		{
			CallRecord call = await vonageClient.VoiceClient.GetCallAsync(callId).WaitAsync(cancellationToken).ConfigureAwait(false);

			return call.Status?.ToUpperInvariant() switch
			{
				"STARTED" => PhoneCallStatus.Queued,
				"RINGING" => PhoneCallStatus.Ringing,
				"ANSWERED" => PhoneCallStatus.InProgress,
				"COMPLETED" => PhoneCallStatus.Completed,
				"BUSY" => PhoneCallStatus.Busy,
				"FAILED" or "REJECTED" => PhoneCallStatus.Failed,
				"UNANSWERED" or "TIMEOUT" => PhoneCallStatus.NoAnswer,
				"CANCELLED" => PhoneCallStatus.Cancelled,
				_ => PhoneCallStatus.Unknown,
			};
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
	/// <param name="message">The message to be spoken during the call via an inline NCCO <see cref="TalkAction"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a string representing the Vonage call <c>uuid</c>, or <c>null</c> if the call could not be queued.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="phoneNumber"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="FormatException">Thrown if <paramref name="phoneNumber"/> is not in a valid format.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the call cannot be initiated due to Vonage API errors.</exception>
	/// <exception cref="OperationCanceledException">Thrown if <paramref name="cancellationToken"/> is cancelled.</exception>
	/// <remarks>
	/// The returned <c>uuid</c> resolves via <see cref="GetPhoneCallStatusAsync"/> - see the class remarks.
	/// Errors are logged and rethrown for upstream handling.
	/// <para>Cancelling stops the wait: the Vonage SDK call takes no <see cref="CancellationToken"/>, so a request already made is not aborted and the call may still be placed.</para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var callId = await service.MakePhoneCallAsync(&quot;+1234567890&quot;, &quot;Your appointment is scheduled.&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="GetPhoneCallStatusAsync"/>
	/// <seealso href="https://developer.vonage.com/en/api/voice#createCall"/>
	public async Task<string?> MakePhoneCallAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumber);
		ArgumentException.ThrowIfNullOrWhiteSpace(message);

		if (!GetPhoneNumberRegex().IsMatch(phoneNumber))
		{
			throw new FormatException("Phone number must be in E.164 format (e.g., +1234567890).");
		}

		cancellationToken.ThrowIfCancellationRequested();

		return await OpsRotaPlusTelemetry.MeasureAsync(
			OpsRotaPlusTelemetry.Channels.PHONE_CALL,
			OpsRotaPlusTelemetry.Providers.VONAGE,
			() => MakePhoneCallCoreAsync(phoneNumber, message, cancellationToken),
			static id => id is not null).ConfigureAwait(false);
	}

	private async Task<string?> MakePhoneCallCoreAsync(string phoneNumber, string message, CancellationToken cancellationToken)
	{
		try
		{
			CallCommand command = new()
			{
				To = [new PhoneEndpoint { Number = phoneNumber }],
				From = new PhoneEndpoint { Number = vonageOptions.FromPhoneNumber },
				Ncco = new Ncco(new TalkAction { Text = message }),
			};

			CallResponse call = await vonageClient.VoiceClient.CreateCallAsync(command).WaitAsync(cancellationToken).ConfigureAwait(false);

			if (string.IsNullOrEmpty(call.Uuid))
			{
				logger?.LogPhoneCallFailed(_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber), call.Status ?? "NoUuidReturned");
				return null;
			}

			return call.Uuid;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error making phone call to {_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber)}", ex);
			throw;
		}
	}
}
