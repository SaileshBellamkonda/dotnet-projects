// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Vonage.Messaging;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusSmsNotificationService.SendSmsAsync"/> validates its input before ever reaching
/// the Vonage API, and that <see cref="OpsRotaPlusSmsNotificationService.GetSmsStatusAsync"/> always throws.
/// </summary>
/// <remarks>
/// Scoped to input validation only for <c>SendSmsAsync</c> - this repo has no live Vonage sandbox credentials, so
/// the send round trip itself is not exercised here. <c>GetSmsStatusAsync</c>'s always-throws behavior is genuine
/// business logic (a real Vonage SDK/platform limitation, not a format guard) and is fully exercised without any
/// network double.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusSmsNotificationServiceTests
{
	private static OpsRotaPlusSmsNotificationService CreateService(ISmsClient? smsClient = null, ILogger<OpsRotaPlusSmsNotificationService>? logger = null, IRedactorProvider? redactorProvider = null)
	{
		Credentials credentials = Credentials.FromApiKeyAndSecret("placeholder-api-key", "placeholder-api-secret");
		VonageClient vonageClient = new(credentials);
		if (smsClient is not null)
		{
			// The SDK takes no replacement client, and its setter is not public.
			typeof(VonageClient).GetProperty(nameof(VonageClient.SmsClient))!.SetValue(vonageClient, smsClient);
		}

		OpsRotaPlusVonageOptions options = new()
		{
			ApiKey = "placeholder-api-key",
			ApiSecret = "placeholder-api-secret",
			ApplicationId = "placeholder-application-id",
			ApplicationPrivateKey = "placeholder-private-key",
			FromPhoneNumber = "+10000000000",
		};

		return new OpsRotaPlusSmsNotificationService(vonageClient, options, logger ?? NullLogger<OpsRotaPlusSmsNotificationService>.Instance, redactorProvider);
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
	public async Task GetSmsStatusAsync_WithAMissingSmsId_ThrowsArgumentException(string? smsId)
	{
		OpsRotaPlusSmsNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.GetSmsStatusAsync(smsId!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetSmsStatusAsync_WithAValidSmsId_AlwaysThrowsNotSupportedException()
	{
		OpsRotaPlusSmsNotificationService service = CreateService();

		await Assert.ThrowsAsync<NotSupportedException>(
			() => service.GetSmsStatusAsync("a-real-looking-message-id", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendSmsAsync_WhenTheSendFails_LogsTheRedactedRecipientOnly()
	{
		const string RECIPIENT = "+12025551234";
		RecordingLogger<OpsRotaPlusSmsNotificationService> logger = new();
		OpsRotaPlusSmsNotificationService service = CreateService(DispatchProxy.Create<ISmsClient, UnreachableSmsClient>(), logger, new MarkerRedaction());

		await Assert.ThrowsAnyAsync<Exception>(
			() => service.SendSmsAsync(RECIPIENT, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		string entry = Assert.Single(logger.Entries);
		Assert.Contains(MarkerRedaction.MARKER, entry, StringComparison.Ordinal);
		Assert.DoesNotContain(RECIPIENT, entry, StringComparison.Ordinal);
	}

	/// <summary>A Vonage SMS client whose every member fails. Not sealed: the dispatch proxy derives from it.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy.Create instantiates a type derived from it.")]
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy.Create derives from the type, so it cannot be sealed.")]
	private class UnreachableSmsClient : DispatchProxy
	{
		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new InvalidOperationException("Vonage is not reachable in a test.");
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
