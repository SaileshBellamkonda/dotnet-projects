// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusPhoneCallNotificationService.MakePhoneCallAsync"/> and
/// <see cref="OpsRotaPlusPhoneCallNotificationService.GetPhoneCallStatusAsync"/> validate their input before ever
/// reaching the Plivo REST API.
/// </summary>
/// <remarks>
/// See <see cref="OpsRotaPlusSmsNotificationServiceTests"/>'s remarks for why this is scoped to input validation
/// only. Every case asserted here throws before the service ever calls <c>plivoApi.Call</c>.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusPhoneCallNotificationServiceTests
{
	private static OpsRotaPlusPhoneCallNotificationService CreateService()
	{
		PlivoApi plivoApi = new("placeholder-auth-id", "placeholder-auth-token");
		OpsRotaPlusPlivoOptions options = new()
		{
			AuthId = "placeholder-auth-id",
			AuthToken = "placeholder-auth-token",
			FromPhoneNumber = "+10000000000",
			AnswerUrl = "https://example.invalid/answer",
		};

		return new OpsRotaPlusPhoneCallNotificationService(plivoApi, options, NullLogger<OpsRotaPlusPhoneCallNotificationService>.Instance);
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
