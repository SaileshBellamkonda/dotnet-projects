// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusPhoneCallNotificationService.MakePhoneCallAsync"/> and
/// <see cref="OpsRotaPlusPhoneCallNotificationService.GetPhoneCallStatusAsync"/> validate their input before ever
/// reaching the Vonage API.
/// </summary>
/// <remarks>
/// Scoped to input validation only - this repo has no live Vonage sandbox credentials, so the send/status round
/// trip itself is not exercised here. Every case asserted here throws before the service ever calls
/// <c>vonageClient.VoiceClient</c>.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusPhoneCallNotificationServiceTests
{
	private static OpsRotaPlusPhoneCallNotificationService CreateService()
	{
		Credentials credentials = Credentials.FromAppIdAndPrivateKey("placeholder-application-id", "placeholder-private-key");
		VonageClient vonageClient = new(credentials);
		OpsRotaPlusVonageOptions options = new()
		{
			ApiKey = "placeholder-api-key",
			ApiSecret = "placeholder-api-secret",
			ApplicationId = "placeholder-application-id",
			ApplicationPrivateKey = "placeholder-private-key",
			FromPhoneNumber = "+10000000000",
		};

		return new OpsRotaPlusPhoneCallNotificationService(vonageClient, options, NullLogger<OpsRotaPlusPhoneCallNotificationService>.Instance);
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
}
