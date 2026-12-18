// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusPhoneCallNotificationService"/> using the Sinch Voice API.
/// </summary>
/// <param name="sinchClient">The Sinch client; Voice operations authenticate via <see cref="OpsRotaPlusSinchOptions.ApplicationKey"/>/<see cref="OpsRotaPlusSinchOptions.ApplicationSecret"/>, through a Voice client created on first use - see the options class remarks.</param>
/// <param name="sinchOptions">Sinch configuration options including the Voice application credentials.</param>
/// <param name="logger">Logger for diagnostics and error reporting; may be <see langword="null"/>.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// Like Vonage, Sinch's Voice API accepts an inline text-to-speech callout directly on the call creation request
/// (<see cref="TextToSpeechCalloutRequest"/>) - no caller-hosted webhook needed to speak <c>message</c>
/// [see <see cref="MakePhoneCallAsync"/>], matching Twilio's/Vonage's inline-markup precedent, not Plivo's/Telnyx's
/// answer-URL delegation.
/// </para>
/// <para>
/// <see cref="GetPhoneCallStatusAsync"/> is addressed by the exact same <c>callId</c> <see cref="MakePhoneCallAsync"/>
/// returns - no request/call id split, matching Vonage but unlike Plivo. Status resolution is coarser than
/// Vonage's, though: Sinch reports only a two-value <c>ONGOING</c>/<c>FINAL</c> status plus a separate result code
/// (<c>ANSWERED</c>/<c>BUSY</c>/<c>NOANSWER</c>/<c>FAILED</c>) once final - both are combined to recover the same
/// granularity Vonage's single status string provides directly.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var callId = await service.MakePhoneCallAsync(&quot;+1234567890&quot;, &quot;Hello!&quot;);
/// var status = await service.GetPhoneCallStatusAsync(callId);
/// </code>
/// </example>
/// <seealso cref="IOpsRotaPlusPhoneCallNotificationService"/>
/// <seealso cref="OpsRotaPlusSinchOptions"/>
/// <seealso href="https://developers.sinch.com/docs/voice/api-reference/"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusPhoneCallNotificationService, so it is not actually unused.")]
internal sealed partial class OpsRotaPlusPhoneCallNotificationService(
	ISinchClient sinchClient,
	OpsRotaPlusSinchOptions sinchOptions,
	ILogger<OpsRotaPlusPhoneCallNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusPhoneCallNotificationService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	/// <summary>The Voice client of the application, created on first use and reused by every call.</summary>
	private readonly Lazy<ISinchVoiceClient> _voiceClient = new(() => sinchClient.Voice(
		sinchOptions.ApplicationKey ?? throw new InvalidOperationException($"{nameof(OpsRotaPlusSinchOptions)}.{nameof(OpsRotaPlusSinchOptions.ApplicationKey)} is not set."),
		sinchOptions.ApplicationSecret ?? throw new InvalidOperationException($"{nameof(OpsRotaPlusSinchOptions)}.{nameof(OpsRotaPlusSinchOptions.ApplicationSecret)} is not set.")));

	#region Private
	/// <summary>
	/// Returns the source-generated regular expression for validating E.164 phone numbers.
	/// </summary>
	/// <returns>A <see cref="Regex"/> instance for E.164 phone number validation.</returns>
	[GeneratedRegex(@"^\+\d{10,15}$")]
	private partial Regex GetPhoneNumberRegex();
	#endregion Private

	/// <summary>
	/// Retrieves the current status of a previously initiated phone call by its call ID.
	/// </summary>
	/// <param name="callId">The Sinch call ID of the phone call to query, as returned by <see cref="MakePhoneCallAsync"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="PhoneCallStatus"/> of the call.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="callId"/> is null or empty.</exception>
	/// <remarks>
	/// Status values are mapped from Sinch's <c>status</c>/<c>result</c> pair to domain enums - see the class
	/// remarks. Errors are logged and rethrown for upstream handling.
	/// </remarks>
	/// <example>
	/// <code>
	/// var status = await service.GetPhoneCallStatusAsync(callId);
	/// </code>
	/// </example>
	/// <seealso cref="PhoneCallStatus"/>
	/// <seealso href="https://developers.sinch.com/docs/voice/api-reference/voice/tag/Calls/"/>
	public async Task<PhoneCallStatus> GetPhoneCallStatusAsync(string callId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(callId);

		try
		{
			ISinchVoiceClient voiceClient = _voiceClient.Value;
			Call call = await voiceClient.Calls.Get(callId, cancellationToken).ConfigureAwait(false);

			if (call.Status == CallStatus.Ongoing)
			{
				return PhoneCallStatus.InProgress;
			}

			return call.Result?.Value switch
			{
				"ANSWERED" => PhoneCallStatus.Completed,
				"BUSY" => PhoneCallStatus.Busy,
				"NOANSWER" => PhoneCallStatus.NoAnswer,
				"FAILED" => PhoneCallStatus.Failed,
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
	/// <param name="message">The message to be spoken during the call via an inline text-to-speech callout.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a string representing the Sinch call ID, or <c>null</c> if the call could not be queued.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="phoneNumber"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="FormatException">Thrown if <paramref name="phoneNumber"/> is not in a valid format.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the call cannot be initiated due to Sinch API errors.</exception>
	/// <remarks>
	/// The returned call ID resolves via <see cref="GetPhoneCallStatusAsync"/> - see the class remarks.
	/// Errors are logged and rethrown for upstream handling.
	/// </remarks>
	/// <example>
	/// <code>
	/// var callId = await service.MakePhoneCallAsync(&quot;+1234567890&quot;, &quot;Your appointment is scheduled.&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="GetPhoneCallStatusAsync"/>
	/// <seealso href="https://developers.sinch.com/docs/voice/getting-started/dotnet_sdk/make-phone-call"/>
	public async Task<string?> MakePhoneCallAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumber);
		ArgumentException.ThrowIfNullOrWhiteSpace(message);

		if (!GetPhoneNumberRegex().IsMatch(phoneNumber))
		{
			throw new FormatException("Phone number must be in E.164 format (e.g., +1234567890).");
		}

		return await OpsRotaPlusTelemetry.MeasureAsync(
			OpsRotaPlusTelemetry.Channels.PHONE_CALL,
			OpsRotaPlusTelemetry.Providers.SINCH,
			() => MakePhoneCallCoreAsync(phoneNumber, message, cancellationToken),
			static id => id is not null).ConfigureAwait(false);
	}

	private async Task<string?> MakePhoneCallCoreAsync(string phoneNumber, string message, CancellationToken cancellationToken)
	{
		try
		{
			ISinchVoiceClient voiceClient = _voiceClient.Value;

			TextToSpeechCalloutRequest request = new()
			{
				Destination = new Destination { Type = DestinationType.Number, Endpoint = phoneNumber },
				Text = message,
			};

			CalloutResponse callout = await voiceClient.Callouts.Tts(request, cancellationToken).ConfigureAwait(false);

			if (string.IsNullOrEmpty(callout.CallId))
			{
				logger?.LogPhoneCallFailed(_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber), "NoCallIdReturned");
				return null;
			}

			return callout.CallId;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error making phone call to {_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber)}", ex);
			throw;
		}
	}
}
