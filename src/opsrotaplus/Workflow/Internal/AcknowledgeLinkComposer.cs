// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Adds a single use acknowledge link to the text of <see cref="OpsRotaPlusMessageComposer"/> for a page to one person.
/// </summary>
/// <remarks>
/// <para>
/// The composer runs inside the step that sends, so the token is in the message only: the step answers nothing of it, and
/// history holds nothing of it. The store gets the SHA-256 hash of the UTF-8 text of the token, which the route that
/// answers the link computes from the address.
/// </para>
/// <para>A page that cannot get a link is sent without one, because a page that is not sent wakes nobody.</para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed partial class AcknowledgeLinkComposer(
	IOpsRotaPlusAcknowledgeTokenStore tokens,
	IOptions<OpsRotaPlusAcknowledgeLinkOptions> options,
	ILogger<AcknowledgeLinkComposer> logger,
	TimeProvider? timeProvider = null) : IOpsRotaPlusMessageComposer
{
	/// <summary>The path of the acknowledge route, which the token follows.</summary>
	public const string PATH = "/opsrotaplus/v1/ack/";

	/// <summary>The words in front of the link.</summary>
	public const string LABEL = "\nAcknowledge: ";

	/// <summary>The length of a token of 32 bytes as base64url text.</summary>
	public const int TOKEN_LENGTH = 43;

	private const int TOKEN_BYTES = 32;
	private const string CUT_MARK = "...";

	private static readonly TimeSpan _lifetime = TimeSpan.FromHours(24);

	private readonly OpsRotaPlusMessageComposer _text = new();

	/// <inheritdoc/>
	public async Task<AlertMessage> ComposeAsync(Alert alert, int level, Guid recipientUserId, NotificationType channel, AlertNotificationPurpose purpose, CancellationToken cancellationToken = default)
	{
		AlertMessage message = await _text.ComposeAsync(alert, level, recipientUserId, channel, purpose, cancellationToken).ConfigureAwait(false);
		OpsRotaPlusAcknowledgeLinkOptions current = options.Value;

		// A page to a shared channel is composed for no user, and a link acknowledges as its user.
		if (recipientUserId == Guid.Empty
			|| alert.Status is not (AlertStatus.Open or AlertStatus.Unacknowledged)
			|| !HasLink(channel, current))
		{
			return message;
		}

		string token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TOKEN_BYTES));

		try
		{
			await tokens.CreateAsync(
				new AcknowledgeTokenCreateRequest
				{
					TokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(token)),
					AlertId = alert.Id,
					UserId = recipientUserId,
					ExpiresAt = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime + _lifetime,
				},
				cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
#pragma warning disable CA1031 // Whatever failed, the page still goes out.
		catch (Exception failure)
#pragma warning restore CA1031
		{
			// The type only: a store may quote what it was given.
			LogNoLink(alert.Id, channel, failure.GetType().Name);
			return message;
		}

		string link = string.Concat(LABEL, current.PublicBaseAddress!.AbsoluteUri.TrimEnd('/'), PATH, token);
		int limit = channel == NotificationType.Sms ? current.MaxSmsBodyLength : AlertMessage.MaxBodyLength;

		return message with { Body = Cut(message.Body, limit - link.Length) + link };
	}

	// A voice call cannot carry a link.
	private static bool HasLink(NotificationType channel, OpsRotaPlusAcknowledgeLinkOptions current)
		=> channel != NotificationType.PhoneCall
			&& (channel is NotificationType.Email or NotificationType.Sms or NotificationType.PushNotification
				|| current.AcknowledgeLinkChannels.Contains(channel));

	private static string Cut(string value, int length)
	{
		if (value.Length <= length)
		{
			return value;
		}

		int end = length - CUT_MARK.Length;
		if (char.IsHighSurrogate(value[end - 1]))
		{
			end--;
		}

		return string.Concat(value.AsSpan(0, end), CUT_MARK);
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "Alert {AlertId} is paged by {Channel} without an acknowledge link, because its token could not be stored ({Failure}).")]
	private partial void LogNoLink(Guid alertId, NotificationType channel, string failure);
}
