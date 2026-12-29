// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Stands in for every notification service and status service, and records what each was asked to send.
/// </summary>
internal sealed class FakeProviders :
	IOpsRotaPlusEmailNotificationService,
	IOpsRotaPlusSmsNotificationService,
	IOpsRotaPlusSmsStatusService,
	IOpsRotaPlusPhoneCallNotificationService,
	IOpsRotaPlusPushNotificationService,
	IOpsRotaPlusSlackNotificationService,
	IOpsRotaPlusTeamsNotificationService
{
	private readonly Lock _gate = new();

	/// <summary>Gets or sets a value indicating whether a send is accepted.</summary>
	public bool Accepts { get; set; } = true;

	/// <summary>Gets or sets what a send or status call of an address throws.</summary>
	public Func<string, Exception?> Failure { get; set; } = _ => null;

	public SmsStatus SmsStatus { get; set; } = SmsStatus.Unknown;

	public PhoneCallStatus CallStatus { get; set; } = PhoneCallStatus.Unknown;

	/// <summary>Gets or sets what an e-mail send waits for before it goes out.</summary>
	public Task EmailGate { get; set; } = Task.CompletedTask;

	/// <summary>Gets how many e-mail sends were started.</summary>
	public int EmailsStarted;

	public List<(NotificationType Channel, string Address, string Text)> Sent { get; } = [];

	public async Task<bool> SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref EmailsStarted);
		await EmailGate.WaitAsync(cancellationToken).ConfigureAwait(false);
		return Send(NotificationType.Email, toEmail, $"{subject}|{body}");
	}

	public Task<string?> SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
		=> Task.FromResult(Send(NotificationType.Sms, phoneNumber, message) ? "sms-1" : null);

	public Task<string?> MakePhoneCallAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
		=> Task.FromResult(Send(NotificationType.PhoneCall, phoneNumber, message) ? "call-1" : null);

	public Task<bool> SendPushNotificationAsync(string recipientId, string message, CancellationToken cancellationToken = default)
		=> Task.FromResult(Send(NotificationType.PushNotification, recipientId, message));

	public Task<bool> SendSlackMessageAsync(string channelId, string message, CancellationToken cancellationToken = default)
		=> Task.FromResult(Send(NotificationType.Slack, channelId, message));

	public Task<bool> SendTeamsMessageAsync(string teamsChannelId, string message, CancellationToken cancellationToken = default)
		=> Task.FromResult(Send(NotificationType.MicrosoftTeams, teamsChannelId, message));

	public Task<SmsStatus> GetSmsStatusAsync(string smsId, CancellationToken cancellationToken = default)
		=> Failure(smsId) is { } failure ? throw failure : Task.FromResult(SmsStatus);

	public Task<PhoneCallStatus> GetPhoneCallStatusAsync(string callId, CancellationToken cancellationToken = default)
		=> Failure(callId) is { } failure ? throw failure : Task.FromResult(CallStatus);

	private bool Send(NotificationType channel, string address, string text)
	{
		if (Failure(address) is { } failure)
		{
			throw failure;
		}

		lock (_gate)
		{
			Sent.Add((channel, address, text));
		}

		return Accepts;
	}
}
