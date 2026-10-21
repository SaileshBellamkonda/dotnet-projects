// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusPhoneCallNotificationService.MakePhoneCallAsync"/> and
/// <see cref="OpsRotaPlusPhoneCallNotificationService.GetPhoneCallStatusAsync"/> validate their input before ever
/// reaching the Telnyx API, and how the status of a call leg is reported.
/// </summary>
/// <remarks>
/// See <see cref="OpsRotaPlusSmsNotificationServiceTests"/>'s remarks for why this is scoped to input validation
/// only. Every input case throws before the service ever calls <c>callControlDialService</c>; the status and failed-call cases are
/// answered by a stub that the Telnyx SDK is given as its message handler, so nothing leaves the process.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusPhoneCallNotificationServiceTests
{
	static OpsRotaPlusPhoneCallNotificationServiceTests() => TelnyxConfiguration.HttpMessageHandler = new CallLegHandler();

	private static OpsRotaPlusPhoneCallNotificationService CreateService(ILogger<OpsRotaPlusPhoneCallNotificationService>? logger = null, IRedactorProvider? redactorProvider = null)
	{
		CallControlDialService callControlDialService = new("placeholder-api-key");
		OpsRotaPlusTelnyxOptions options = new()
		{
			ApiKey = "placeholder-api-key",
			FromPhoneNumber = "+10000000000",
			ConnectionId = "placeholder-connection-id",
			WebhookUrl = "https://example.invalid/webhook",
		};

		return new OpsRotaPlusPhoneCallNotificationService(callControlDialService, options, logger ?? NullLogger<OpsRotaPlusPhoneCallNotificationService>.Instance, redactorProvider);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MakePhoneCallAsync_WithAMissingPhoneNumber_ThrowsArgumentException(string? phoneNumber)
	{
		OpsRotaPlusPhoneCallNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.MakePhoneCallAsync(phoneNumber!, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MakePhoneCallAsync_WithAMissingMessage_ThrowsArgumentException(string? message)
	{
		OpsRotaPlusPhoneCallNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.MakePhoneCallAsync("+12025551234", message!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("2025551234")]
	[InlineData("+1202555")]
	[InlineData("+1abc5551234")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MakePhoneCallAsync_WithANonE164PhoneNumber_ThrowsFormatException(string phoneNumber)
	{
		OpsRotaPlusPhoneCallNotificationService service = CreateService();

		await Assert.ThrowsAsync<FormatException>(
			() => service.MakePhoneCallAsync(phoneNumber, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetPhoneCallStatusAsync_WithAMissingCallId_ThrowsArgumentException(string? callId)
	{
		OpsRotaPlusPhoneCallNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.GetPhoneCallStatusAsync(callId!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("alive-leg", PhoneCallStatus.InProgress)]
	[InlineData("dead-leg", PhoneCallStatus.Unknown)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetPhoneCallStatusAsync_ReportsWhetherTheLegIsStillUp(string callId, PhoneCallStatus expected)
	{
		PhoneCallStatus status = await CreateService().GetPhoneCallStatusAsync(callId, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MakePhoneCallAsync_WhenTheCallFails_LogsTheRedactedRecipientOnly()
	{
		const string RECIPIENT = "+12025551234";
		RecordingLogger<OpsRotaPlusPhoneCallNotificationService> logger = new();
		OpsRotaPlusPhoneCallNotificationService service = CreateService(logger, new MarkerRedaction());

		await Assert.ThrowsAnyAsync<Exception>(
			() => service.MakePhoneCallAsync(RECIPIENT, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		string entry = Assert.Single(logger.Entries);
		Assert.Contains(MarkerRedaction.MARKER, entry, StringComparison.Ordinal);
		Assert.DoesNotContain(RECIPIENT, entry, StringComparison.Ordinal);
	}

	/// <summary>Answers the retrieval of a call leg, alive unless the call identifier starts with <c>dead</c>, and refuses every dial.</summary>
	private sealed class CallLegHandler : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			if (request.Method == HttpMethod.Post)
			{
				return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
				{
					Content = new StringContent("""{"errors":[{"code":"10000","title":"Dial refused in a test."}]}""", Encoding.UTF8, "application/json"),
					RequestMessage = request,
				});
			}

			bool alive = !request.RequestUri!.AbsolutePath.Contains("dead", StringComparison.Ordinal);
			string body = alive
				? """{"data":{"call_control_id":"id","is_alive":true,"record_type":"call"}}"""
				: """{"data":{"call_control_id":"id","is_alive":false,"record_type":"call"}}""";

			return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
			{
				Content = new StringContent(body, Encoding.UTF8, "application/json"),
				RequestMessage = request,
			});
		}
	}

	/// <summary>Keeps every log entry as its message followed by its exception.</summary>
	private sealed class RecordingLogger<T> : ILogger<T>
	{
		public List<string> Entries { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Entries.Add(formatter(state, exception) + exception);
	}

	/// <summary>Redacts the PhoneNumber classification to a marker and leaves every other value as it is.</summary>
	private sealed class MarkerRedaction : Redactor, IRedactorProvider
	{
		public const string MARKER = "<masked-recipient>";

		public Redactor GetRedactor(DataClassificationSet classifications)
			=> classifications.Equals(new DataClassificationSet(Taxonomy.PhoneNumber)) ? this : NullRedactor.Instance;

		public override int GetRedactedLength(ReadOnlySpan<char> input) => MARKER.Length;

		public override int Redact(ReadOnlySpan<char> source, Span<char> destination)
		{
			MARKER.CopyTo(destination);
			return MARKER.Length;
		}
	}
}
