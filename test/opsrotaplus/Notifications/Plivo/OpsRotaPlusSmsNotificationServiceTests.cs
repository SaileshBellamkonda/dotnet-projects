// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves the Plivo <see cref="OpsRotaPlusSmsNotificationService"/> validates its input before ever reaching the Plivo
/// REST API, and honours the cancellation token although the SDK calls accept none.
/// </summary>
/// <remarks>
/// This repo has no live Plivo sandbox credentials, so the send/status round trip itself is not exercised here. The input
/// cases throw before the service ever calls <c>plivoApi.Message</c>; the cancellation cases replace the HTTP client of the
/// placeholder-credential <see cref="PlivoApi"/> with a <see cref="HeldPlivoHttpClient"/>, so nothing leaves the process.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusSmsNotificationServiceTests
{
	private static OpsRotaPlusSmsNotificationService CreateService(HeldPlivoHttpClient? httpClient = null, ILogger<OpsRotaPlusSmsNotificationService>? logger = null, IRedactorProvider? redactorProvider = null)
	{
		PlivoApi plivoApi = new("placeholder-auth-id", "placeholder-auth-token");
		if (httpClient is not null)
		{
			plivoApi.Client._client = httpClient;
		}

		OpsRotaPlusPlivoOptions options = new()
		{
			AuthId = "placeholder-auth-id",
			AuthToken = "placeholder-auth-token",
			FromPhoneNumber = "+10000000000",
			AnswerUrl = "https://example.invalid/answer",
		};

		return new OpsRotaPlusSmsNotificationService(plivoApi, options, logger ?? NullLogger<OpsRotaPlusSmsNotificationService>.Instance, redactorProvider);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendSmsAsync_WithAMissingPhoneNumber_ThrowsArgumentException(string? phoneNumber)
	{
		OpsRotaPlusSmsNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendSmsAsync(phoneNumber!, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendSmsAsync_WithAMissingMessage_ThrowsArgumentException(string? message)
	{
		OpsRotaPlusSmsNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendSmsAsync("+12025551234", message!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("2025551234")]
	[InlineData("+1202555")]
	[InlineData("+1abc5551234")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendSmsAsync_WithANonE164PhoneNumber_ThrowsFormatException(string phoneNumber)
	{
		OpsRotaPlusSmsNotificationService service = CreateService();

		await Assert.ThrowsAsync<FormatException>(
			() => service.SendSmsAsync(phoneNumber, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetSmsStatusAsync_WithAMissingSmsId_ThrowsArgumentExceptionWithoutCallingPlivo(string? smsId)
	{
		HeldPlivoHttpClient httpClient = new();
		httpClient.Release();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => CreateService(httpClient).GetSmsStatusAsync(smsId!, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(0, httpClient.Requests);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Operation_WithACancelledToken_ThrowsWithoutCallingPlivo(bool send)
	{
		HeldPlivoHttpClient httpClient = new();
		httpClient.Release();
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(CreateService(httpClient), send, cancelled.Token)).ConfigureAwait(true);

		Assert.Equal(0, httpClient.Requests);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Operation_CancelledWhilePlivoIsSilent_StopsWaiting(bool send)
	{
		HeldPlivoHttpClient httpClient = new();
		using CancellationTokenSource source = new();

		Task operation = RunAsync(CreateService(httpClient), send, source.Token);
		Assert.False(operation.IsCompleted);
		await source.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		Assert.Equal(1, httpClient.Requests);
		httpClient.Release();
	}

	private static Task RunAsync(OpsRotaPlusSmsNotificationService service, bool send, CancellationToken cancellationToken)
		=> send
			? service.SendSmsAsync("+12025551234", "hello", cancellationToken)
			: service.GetSmsStatusAsync("00000000-0000-0000-0000-000000000001", cancellationToken);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendSmsAsync_WhenTheSendFails_LogsTheRedactedRecipientOnly()
	{
		const string RECIPIENT = "+12025551234";
		RecordingLogger<OpsRotaPlusSmsNotificationService> logger = new();
		HeldPlivoHttpClient httpClient = new();
		httpClient.Release();
		OpsRotaPlusSmsNotificationService service = CreateService(httpClient, logger, new MarkerRedaction());

		await Assert.ThrowsAnyAsync<Exception>(
			() => service.SendSmsAsync(RECIPIENT, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		string entry = Assert.Single(logger.Entries);
		Assert.Contains(MarkerRedaction.MARKER, entry, StringComparison.Ordinal);
		Assert.DoesNotContain(RECIPIENT, entry, StringComparison.Ordinal);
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
