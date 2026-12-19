// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves the Twilio <see cref="OpsRotaPlusSmsNotificationService"/> refuses a blank message identifier and honours the cancellation token,
/// although the Twilio SDK calls accept none.
/// </summary>
/// <remarks>
/// A <see cref="HeldRestClient"/> stands in for Twilio's REST client and never answers, so nothing leaves the process.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpsRotaPlusSmsNotificationServiceTests
{
	private const string PHONE_NUMBER = "+12025551234";

	private const string SMS_ID = "SM00000000000000000000000000000001";

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public async Task GetSmsStatusAsync_WithAMissingSmsId_ThrowsArgumentExceptionWithoutCallingTwilio(string? smsId)
	{
		HeldRestClient restClient = new();
		restClient.Answer.SetException(new InvalidOperationException("Twilio must not be called."));

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => CreateService(restClient).GetSmsStatusAsync(smsId!, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(0, restClient.Requests);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Operation_WithACancelledToken_ThrowsWithoutCallingTwilio(bool send)
	{
		HeldRestClient restClient = new();
		restClient.Answer.SetException(new InvalidOperationException("Twilio must not be called."));
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(CreateService(restClient), send, cancelled.Token)).ConfigureAwait(true);

		Assert.Equal(0, restClient.Requests);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Operation_CancelledWhileTwilioIsSilent_StopsWaiting(bool send)
	{
		HeldRestClient restClient = new();
		using CancellationTokenSource source = new();

		Task operation = RunAsync(CreateService(restClient), send, source.Token);
		Assert.False(operation.IsCompleted);
		await source.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		Assert.Equal(1, restClient.Requests);
	}

	[Theory]
	[InlineData("2025551234")]
	[InlineData("+1202555")]
	[InlineData("+1abc5551234")]
	public async Task SendSmsAsync_WithANonE164PhoneNumber_ThrowsFormatExceptionWithoutCallingTwilio(string phoneNumber)
	{
		HeldRestClient restClient = new();
		restClient.Answer.SetException(new InvalidOperationException("Twilio must not be called."));

		FormatException exception = await Assert.ThrowsAsync<FormatException>(
			() => CreateService(restClient).SendSmsAsync(phoneNumber, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal("Phone number must be in E.164 format (e.g., +1234567890).", exception.Message);
		Assert.Equal(0, restClient.Requests);
	}

	private static OpsRotaPlusSmsNotificationService CreateService(ITwilioRestClient restClient)
	{
		OpsRotaPlusTwilioOptions options = new()
		{
			AccountSid = "ACplaceholder",
			AuthToken = "placeholder-auth-token",
			FromPhoneNumber = "+10000000000",
		};

		return new OpsRotaPlusSmsNotificationService(restClient, options, NullLogger<OpsRotaPlusSmsNotificationService>.Instance);
	}

	private static Task RunAsync(OpsRotaPlusSmsNotificationService service, bool send, CancellationToken cancellationToken)
		=> send
			? service.SendSmsAsync(PHONE_NUMBER, "hello", cancellationToken)
			: service.GetSmsStatusAsync(SMS_ID, cancellationToken);

	/// <summary>Counts the requests and answers them only when a test completes <see cref="Answer"/>.</summary>
	private sealed class HeldRestClient : ITwilioRestClient
	{
		public TaskCompletionSource<Twilio.Http.Response> Answer { get; } = new();

		public int Requests { get; private set; }

		public string AccountSid => "ACplaceholder";

		public string Region => string.Empty;

		public Twilio.Http.HttpClient HttpClient => throw new NotSupportedException();

		public Twilio.Http.Response Request(Twilio.Http.Request request) => throw new NotSupportedException();

		public Task<Twilio.Http.Response> RequestAsync(Twilio.Http.Request request)
		{
			Requests++;
			return Answer.Task;
		}
	}
}
