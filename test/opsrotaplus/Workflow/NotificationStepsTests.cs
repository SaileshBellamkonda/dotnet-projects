// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Workflow.Internal;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Tests the e-mail, SMS, call and push steps over a fake contact resolver and fake notification services.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NotificationStepsTests
{
	// Seeded as the address and quoted by the failing provider, so a failure that repeats it is caught.
	private const string Address = "jane.doe@example.com";

	private static readonly Guid UserId = Guid.Parse("00000000-0000-0000-0000-000000000001");

	private readonly FakeResolver _resolver = new() { Address = Address };
	private readonly FakeProvider _provider = new();

	public static TheoryData<string> Sends => ["email", "sms", "call", "push"];

	public static TheoryData<string> Operations => ["email", "sms", "call", "push", "sms-status", "call-status"];

	[Theory]
	[InlineData("email", NotificationType.Email)]
	[InlineData("sms", NotificationType.Sms)]
	[InlineData("call", NotificationType.PhoneCall)]
	[InlineData("push", NotificationType.PushNotification)]
	public async Task Send_PassesTheAddressOfTheChannelToTheService(string operation, NotificationType channel)
	{
		object? answer = await Run(Steps(), operation);

		Assert.Equal((UserId, channel), Assert.Single(_resolver.Asked));
		Assert.Equal(Address, _provider.Recipient);
		Assert.Equal(operation is "email" or "push" ? true : "message-1", answer);
	}

	// A provider answers false or null for a send that failed without throwing; the step must not turn that into success.
	[Theory]
	[MemberData(nameof(Sends))]
	public async Task Send_ServiceAnswersNotSent_PassesTheAnswerOn(string operation)
	{
		_provider.Refuses = true;

		object? answer = await Run(Steps(), operation);

		Assert.Equal(operation is "email" or "push" ? false : null, answer);
	}

	[Theory]
	[MemberData(nameof(Sends))]
	public async Task Send_NoAddress_AnswersNotSentWithoutCallingTheService(string operation)
	{
		_resolver.Address = null;

		object? answer = await Run(Steps(), operation);

		Assert.Equal(operation is "email" or "push" ? false : null, answer);
		Assert.Null(_provider.Recipient);
	}

	[Theory]
	[InlineData("sms-status")]
	[InlineData("call-status")]
	public async Task Status_AsksTheServiceForTheId(string operation)
	{
		object? answer = await Run(Steps(), operation);

		Assert.Equal("message-1", _provider.Recipient);
		Assert.Equal(operation == "sms-status" ? SmsStatus.Delivered : PhoneCallStatus.Completed, answer);
	}

	[Theory]
	[InlineData("email", "Email")]
	[InlineData("sms", "Sms")]
	[InlineData("call", "PhoneCall")]
	[InlineData("push", "PushNotification")]
	[InlineData("sms-status", "Sms")]
	[InlineData("call-status", "PhoneCall")]
	public async Task Operation_NoService_FailsNamingTheChannel(string operation, string channel)
	{
		OpsRotaPlusNotificationSteps steps = Steps(new ServiceCollection());

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Run(steps, operation));

		Assert.Contains($" {channel} ", exception.Message, StringComparison.Ordinal);
	}

	// Provider error texts can quote the address, and a step failure is recorded in workflow history.
	[Theory]
	[MemberData(nameof(Operations))]
	public async Task Operation_ProviderThrows_FailsWithoutTheProvidersText(string operation)
	{
		_provider.Failure = new HttpRequestException($"Cannot send to {Address}", new InvalidOperationException(Address), HttpStatusCode.BadRequest);

		NotificationFailedException exception = await Assert.ThrowsAsync<NotificationFailedException>(() => Run(Steps(), operation));

		Assert.Null(exception.InnerException);
		Assert.DoesNotContain(Address, exception.ToString(), StringComparison.Ordinal);
		Assert.Contains(nameof(FakeProvider), exception.Message, StringComparison.Ordinal);
		Assert.Contains("400", exception.Message, StringComparison.Ordinal);
		Assert.Contains(operation is "sms-status" or "call-status" ? "message-1" : UserId.ToString(), exception.Message, StringComparison.Ordinal);
	}

	// A host can register its own resolver, and its errors can quote the address it was looking up.
	[Theory]
	[MemberData(nameof(Sends))]
	public async Task Send_ResolverThrows_FailsWithoutTheResolversText(string operation)
	{
		_resolver.Failure = new InvalidOperationException($"No route to {Address}", new InvalidOperationException(Address));

		NotificationFailedException exception = await Assert.ThrowsAsync<NotificationFailedException>(() => Run(Steps(), operation));

		Assert.Null(exception.InnerException);
		Assert.DoesNotContain(Address, exception.ToString(), StringComparison.Ordinal);
		Assert.Contains(nameof(FakeResolver), exception.Message, StringComparison.Ordinal);
		Assert.Contains(UserId.ToString(), exception.Message, StringComparison.Ordinal);
		Assert.Null(_provider.Recipient);
	}

	[Fact]
	public async Task Send_CallerCancelsDuringTheLookup_IsACancellationWithoutTheResolversText()
	{
		using CancellationTokenSource source = new();
		await source.CancelAsync();
		_resolver.Failure = new OperationCanceledException(Address);

		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => Steps().SendSmsAsync(UserId, "text", source.Token));

		Assert.DoesNotContain(Address, exception.ToString(), StringComparison.Ordinal);
	}

	// A client's own timeout surfaces as a cancellation that the caller did not ask for.
	[Fact]
	public async Task Send_ProviderTimesOut_IsAFailure()
	{
		_provider.Failure = new TaskCanceledException(Address);

		NotificationFailedException exception = await Assert.ThrowsAsync<NotificationFailedException>(() => Run(Steps(), "sms"));

		Assert.DoesNotContain(Address, exception.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Send_CallerCancels_IsACancellationWithoutTheProvidersText()
	{
		using CancellationTokenSource source = new();
		_provider.Failure = new OperationCanceledException(Address);
		_provider.OnCall = source.Cancel;

		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => Steps().SendSmsAsync(UserId, "text", source.Token));

		Assert.DoesNotContain(Address, exception.ToString(), StringComparison.Ordinal);
	}

	private static async Task<object?> Run(OpsRotaPlusNotificationSteps steps, string operation)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		return operation switch
		{
			"email" => await steps.SendEmailAsync(UserId, "subject", "body", cancellationToken).ConfigureAwait(false),
			"sms" => await steps.SendSmsAsync(UserId, "text", cancellationToken).ConfigureAwait(false),
			"call" => await steps.MakePhoneCallAsync(UserId, "text", cancellationToken).ConfigureAwait(false),
			"push" => await steps.SendPushNotificationAsync(UserId, "text", cancellationToken).ConfigureAwait(false),
			"sms-status" => await steps.GetSmsStatusAsync("message-1", cancellationToken).ConfigureAwait(false),
			_ => await steps.GetPhoneCallStatusAsync("message-1", cancellationToken).ConfigureAwait(false),
		};
	}

	// Registered under a service key per channel, so that a step that ignores the options finds nothing.
	private OpsRotaPlusNotificationSteps Steps()
		=> Steps(new ServiceCollection()
			.AddKeyedSingleton<IOpsRotaPlusEmailNotificationService>("mail", _provider)
			.AddKeyedSingleton<IOpsRotaPlusSmsNotificationService>("text", _provider)
			.AddKeyedSingleton<IOpsRotaPlusSmsStatusService>("text", _provider)
			.AddKeyedSingleton<IOpsRotaPlusPhoneCallNotificationService>("voice", _provider)
			.AddKeyedSingleton<IOpsRotaPlusPushNotificationService>("push", _provider));

	private OpsRotaPlusNotificationSteps Steps(IServiceCollection services)
		=> new(
			services.BuildServiceProvider(),
			_resolver,
			Options.Create(new OpsRotaPlusStepsOptions
			{
				EmailServiceKey = "mail",
				SmsServiceKey = "text",
				PhoneCallServiceKey = "voice",
				PushServiceKey = "push",
			}));

	private sealed class FakeResolver : IOpsRotaPlusContactResolver
	{
		public string? Address { get; set; }

		public Exception? Failure { get; set; }

		public List<(Guid UserId, NotificationType Channel)> Asked { get; } = [];

		public Task<string?> ResolveUserAddressAsync(Guid userId, NotificationType channel, CancellationToken cancellationToken = default)
		{
			Asked.Add((userId, channel));
			return Failure is null ? Task.FromResult(Address) : Task.FromException<string?>(Failure);
		}

		public Task<string?> ResolveGroupAddressAsync(Guid groupId, NotificationType channel, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();
	}

	private sealed class FakeProvider :
		IOpsRotaPlusEmailNotificationService,
		IOpsRotaPlusSmsNotificationService,
		IOpsRotaPlusSmsStatusService,
		IOpsRotaPlusPhoneCallNotificationService,
		IOpsRotaPlusPushNotificationService
	{
		public string? Recipient { get; private set; }

		public bool Refuses { get; set; }

		public Exception? Failure { get; set; }

		public Action? OnCall { get; set; }

		public Task<bool> SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
			=> Answer(toEmail, !Refuses);

		public Task<string?> SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
			=> Answer(phoneNumber, Refuses ? null : "message-1");

		public Task<SmsStatus> GetSmsStatusAsync(string smsId, CancellationToken cancellationToken = default)
			=> Answer(smsId, SmsStatus.Delivered);

		public Task<string?> MakePhoneCallAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
			=> Answer(phoneNumber, Refuses ? null : "message-1");

		public Task<PhoneCallStatus> GetPhoneCallStatusAsync(string callId, CancellationToken cancellationToken = default)
			=> Answer(callId, PhoneCallStatus.Completed);

		public Task<bool> SendPushNotificationAsync(string recipientId, string message, CancellationToken cancellationToken = default)
			=> Answer(recipientId, !Refuses);

		private Task<T> Answer<T>(string recipient, T answer)
		{
			Recipient = recipient;
			OnCall?.Invoke();
			return Failure is null ? Task.FromResult(answer) : Task.FromException<T>(Failure);
		}
	}
}
