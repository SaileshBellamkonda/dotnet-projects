// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.OpsRotaPlus.Workflow.CustomSteps;

/// <summary>Something a stand-in provider was asked to do.</summary>
/// <param name="Channel"><c>email</c>, <c>sms</c> or <c>call</c>.</param>
/// <param name="To">The address or number.</param>
internal sealed record Contact(string Channel, string To);

/// <summary>
/// Stands in for the providers of e-mail, SMS and calls. Nothing is sent. The first call of all is not answered, so that a
/// run shows the next person being tried.
/// </summary>
/// <param name="output">Where it tells what it was asked.</param>
internal sealed class StandInChannels(TextWriter output)
	: IOpsRotaPlusEmailNotificationService, IOpsRotaPlusSmsNotificationService, IOpsRotaPlusPhoneCallNotificationService
{
	private readonly ConcurrentQueue<Contact> _contacts = new();

	private int _calls;

	/// <summary>Gets what was asked of the providers, oldest first.</summary>
	public IReadOnlyList<Contact> Contacts => [.. _contacts];

	/// <inheritdoc/>
	public Task<bool> SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
	{
		Record("email", toEmail, subject);
		return Task.FromResult(true);
	}

	/// <inheritdoc/>
	public Task<string?> SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
	{
		Record("sms", phoneNumber, message);
		return Task.FromResult<string?>(Guid.NewGuid().ToString("N"));
	}

	/// <inheritdoc/>
	public Task<string?> MakePhoneCallAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
	{
		string id = $"call-{Interlocked.Increment(ref _calls)}";
		Record("call", phoneNumber, message);
		return Task.FromResult<string?>(id);
	}

	/// <inheritdoc/>
	public Task<PhoneCallStatus> GetPhoneCallStatusAsync(string callId, CancellationToken cancellationToken = default)
		=> Task.FromResult(callId == "call-1" ? PhoneCallStatus.NoAnswer : PhoneCallStatus.Completed);

	private void Record(string channel, string to, string text)
	{
		_contacts.Enqueue(new Contact(channel, to));
		output.WriteLine($"{channel} to {to}: {text}");
	}
}
