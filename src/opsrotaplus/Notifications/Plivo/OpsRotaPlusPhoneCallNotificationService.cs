// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusPhoneCallNotificationService"/> using the Plivo Voice API.
/// </summary>
/// <param name="plivoApi">The Plivo API client for REST operations.</param>
/// <param name="plivoOptions">Plivo configuration options including sender phone number and answer URL.</param>
/// <param name="logger">Logger for diagnostics and error reporting; may be <see langword="null"/>.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// Supports asynchronous call initiation and status tracking with E.164 phone number validation. Maps Plivo call
/// status to domain-specific enums. Thread-safe. A cancelled token stops the wait for Plivo, but does not abort a request already made.
/// </para>
/// <para>
/// <b>Plivo limitation, not a bug in this class:</b> Plivo's <c>Call.Create</c> response carries only a
/// <c>request_uuid</c> (an identifier for the API request itself) - the platform assigns the actual
/// <c>call_uuid</c> a live call leg is addressed by only once the call starts ringing, and surfaces it solely via
/// webhook callbacks (<c>answerUrl</c>/<c>ringUrl</c>/<c>statusUrl</c>) or a live-call query, neither of which this
/// class - a plain notification-channel wrapper with no webhook receiver of its own - can observe. <see
/// cref="MakePhoneCallAsync"/> therefore returns the <c>request_uuid</c> for audit/correlation purposes only; it is
/// <b>not</b> guaranteed to resolve via <see cref="GetPhoneCallStatusAsync"/>, which requires a genuine
/// <c>call_uuid</c> obtained separately (e.g. from the caller's own <c>answerUrl</c>/<c>statusUrl</c>
/// infrastructure). This is a real Plivo platform constraint, verified against Plivo's own API reference, not an
/// implementation gap.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var callId = await service.MakePhoneCallAsync(&quot;+1234567890&quot;, &quot;Hello!&quot;);
/// var status = await service.GetPhoneCallStatusAsync(callId);
/// </code>
/// </example>
/// <seealso cref="IOpsRotaPlusPhoneCallNotificationService"/>
/// <seealso cref="OpsRotaPlusPlivoOptions"/>
/// <seealso href="https://www.plivo.com/docs/voice/api/call/make-a-call"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusPhoneCallNotificationService, so it is not actually unused.")]
internal sealed partial class OpsRotaPlusPhoneCallNotificationService(
	PlivoApi plivoApi,
	OpsRotaPlusPlivoOptions plivoOptions,
	ILogger<OpsRotaPlusPhoneCallNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusPhoneCallNotificationService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	#region Private
	/// <summary>
	/// Returns the source-generated regular expression for validating E.164 phone numbers.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This regex enforces the E.164 international phone number format, which requires a leading plus sign followed by 10 to 15 digits.
	/// </para>
	/// <para>
	/// <list type="bullet">
	///   <item>Used to validate input for <see cref="MakePhoneCallAsync"/> and ensure compliance with Plivo API requirements.</item>
	///   <item>The regex is source generated and thread safe.</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <returns>A <see cref="Regex"/> instance for E.164 phone number validation.</returns>
	[GeneratedRegex(@"^\+\d{10,15}$")]
	private partial Regex GetPhoneNumberRegex();

	/// <summary>
	/// Builds the answer URL Plivo requests when the call is picked up, carrying the message as the <c>text</c> query parameter.
	/// </summary>
	/// <param name="answerUrl">The configured answer URL.</param>
	/// <param name="message">The message to be spoken during the call.</param>
	/// <returns>The answer URL with the message appended as the <c>text</c> query parameter, after any query the URL already carries.</returns>
	/// <exception cref="UriFormatException">Thrown if <paramref name="answerUrl"/> is not an absolute URL.</exception>
	/// <remarks>
	/// The message travels in the URL, so it can appear in the access logs of the answer endpoint and any proxy in front of it,
	/// and is limited by the URL length those accept; keep it short and free of secrets.
	/// </remarks>
	internal static string BuildAnswerUrl(string? answerUrl, string message)
	{
		UriBuilder builder = new(new Uri(answerUrl ?? string.Empty, UriKind.Absolute));
		string existingQuery = builder.Query.TrimStart('?');
		string textParameter = $"text={Uri.EscapeDataString(message)}";
		builder.Query = existingQuery.Length == 0 ? textParameter : $"{existingQuery}&{textParameter}";

		return builder.Uri.AbsoluteUri;
	}
	#endregion Private

	/// <summary>
	/// Retrieves the current status of a previously initiated phone call by its call UUID.
	/// </summary>
	/// <param name="callId">The Plivo <c>call_uuid</c> of the phone call to query - not the <c>request_uuid</c> returned by <see cref="MakePhoneCallAsync"/>; see the class remarks.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="PhoneCallStatus"/> of the call.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="callId"/> is null or empty.</exception>
	/// <exception cref="OperationCanceledException">Thrown if <paramref name="cancellationToken"/> is cancelled.</exception>
	/// <remarks>
	/// Status values are mapped from Plivo's <c>call_status</c> to domain enums. Errors are logged and rethrown for upstream handling.
	/// Cancelling stops the wait: the Plivo SDK call takes no <see cref="CancellationToken"/>, so a request already made is not aborted.
	/// </remarks>
	/// <example>
	/// <code>
	/// var status = await service.GetPhoneCallStatusAsync(callUuid);
	/// </code>
	/// </example>
	/// <seealso cref="PhoneCallStatus"/>
	/// <seealso href="https://www.plivo.com/docs/voice/api/call/retrieve-a-call"/>
	public async Task<PhoneCallStatus> GetPhoneCallStatusAsync(string callId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(callId);

		cancellationToken.ThrowIfCancellationRequested();

		try
		{
			Call call = await Task.Run(() => plivoApi.Call.Get(callId), cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);

			return call.CallStatus?.ToUpperInvariant() switch
			{
				"QUEUED" => PhoneCallStatus.Queued,
				"RINGING" => PhoneCallStatus.Ringing,
				"IN-PROGRESS" => PhoneCallStatus.InProgress,
				"COMPLETED" => PhoneCallStatus.Completed,
				"BUSY" => PhoneCallStatus.Busy,
				"FAILED" => PhoneCallStatus.Failed,
				"NO-ANSWER" or "TIMEOUT" => PhoneCallStatus.NoAnswer,
				"CANCEL" or "CANCELED" or "CANCELLED" => PhoneCallStatus.Cancelled,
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
	/// <param name="message">The message to be delivered during the call, passed as a URL-encoded <c>text</c> query parameter to <see cref="OpsRotaPlusPlivoOptions.AnswerUrl"/>, merged into any query that URL already has. The message therefore travels in a GET URL: it can reach access logs and is bounded by URL length limits.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a string representing the Plivo <c>request_uuid</c> for audit/correlation, or <c>null</c> if the call could not be queued.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="phoneNumber"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="FormatException">Thrown if <paramref name="phoneNumber"/> is not in a valid format.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the call cannot be initiated due to Plivo API errors.</exception>
	/// <exception cref="OperationCanceledException">Thrown if <paramref name="cancellationToken"/> is cancelled.</exception>
	/// <remarks>
	/// See the class remarks for why the returned identifier does not resolve via <see cref="GetPhoneCallStatusAsync"/>.
	/// Errors are logged and rethrown for upstream handling. Cancelling stops the wait: the Plivo SDK call takes no <see cref="CancellationToken"/>, so a request already made is not aborted and the call may still be placed.
	/// </remarks>
	/// <example>
	/// <code>
	/// var callId = await service.MakePhoneCallAsync(&quot;+1234567890&quot;, &quot;Your appointment is scheduled.&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="GetPhoneCallStatusAsync"/>
	/// <seealso href="https://www.plivo.com/docs/voice/api/call/make-a-call"/>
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
			OpsRotaPlusTelemetry.Providers.PLIVO,
			() => MakePhoneCallCoreAsync(phoneNumber, message, cancellationToken),
			static id => id is not null).ConfigureAwait(false);
	}

	private async Task<string?> MakePhoneCallCoreAsync(string phoneNumber, string message, CancellationToken cancellationToken)
	{
		try
		{
			string answerUrl = BuildAnswerUrl(plivoOptions.AnswerUrl, message);

			CallCreateResponse call = await Task.Run(
				() => plivoApi.Call.Create(
					from: plivoOptions.FromPhoneNumber,
					to: [phoneNumber],
					answerUrl: answerUrl,
					answerMethod: "GET"),
				cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);

			if (string.IsNullOrEmpty(call.RequestUuid))
			{
				logger?.LogPhoneCallFailed(_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber), "NoRequestUuidReturned");
				return null;
			}

			return call.RequestUuid;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error making phone call to {_redactors.Redact(Taxonomy.PhoneNumber, phoneNumber)}", ex);
			throw;
		}
	}
}
