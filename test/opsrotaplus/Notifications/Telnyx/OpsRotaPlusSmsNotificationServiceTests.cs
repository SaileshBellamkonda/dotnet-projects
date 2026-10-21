// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusSmsNotificationService.SendSmsAsync"/> validates its input before ever reaching
/// the Telnyx API.
/// </summary>
/// <remarks>
/// Scoped to input validation only - the Telnyx .NET SDK exposes no client interface to mock, and this repo has
/// no live Telnyx sandbox credentials, so the send/status round trip itself is not exercised here. Constructing
/// the service with a placeholder-credential <see cref="MessageService"/> is safe for these tests specifically
/// because every case asserted here throws before the service ever calls <c>messageService</c>.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusSmsNotificationServiceTests
{
	private static OpsRotaPlusSmsNotificationService CreateService()
	{
		MessageService messageService = new("placeholder-api-key");
		OpsRotaPlusTelnyxOptions options = new()
		{
			ApiKey = "placeholder-api-key",
			FromPhoneNumber = "+10000000000",
			ConnectionId = "placeholder-connection-id",
			WebhookUrl = "https://example.invalid/webhook",
		};

		return new OpsRotaPlusSmsNotificationService(messageService, options, NullLogger<OpsRotaPlusSmsNotificationService>.Instance);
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
}
