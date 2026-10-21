// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusPhoneCallNotificationService.MakePhoneCallAsync"/> validates its input before ever
/// reaching the Twilio REST API, and sends the message as escaped TwiML rather than as raw TwiML.
/// </summary>
/// <remarks>
/// A <see cref="CapturingRestClient"/> stands in for Twilio's REST client, so the call-creation request the service
/// builds can be read without any network call.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusPhoneCallNotificationServiceTests
{
	private const string PHONE_NUMBER = "+12025551234";

	private static OpsRotaPlusPhoneCallNotificationService CreateService(ITwilioRestClient restClient)
	{
		OpsRotaPlusTwilioOptions options = new()
		{
			AccountSid = "ACplaceholder",
			AuthToken = "placeholder-auth-token",
			FromPhoneNumber = "+10000000000",
		};

		return new OpsRotaPlusPhoneCallNotificationService(restClient, options, NullLogger<OpsRotaPlusPhoneCallNotificationService>.Instance);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MakePhoneCallAsync_WithAMissingMessage_ThrowsArgumentException(string? message)
	{
		CapturingRestClient restClient = new();
		OpsRotaPlusPhoneCallNotificationService service = CreateService(restClient);

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.MakePhoneCallAsync(PHONE_NUMBER, message!, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Empty(restClient.Requests);
	}

	[Theory]
	[InlineData("2025551234")]
	[InlineData("+1202555")]
	[InlineData("+1abc5551234")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MakePhoneCallAsync_WithANonE164PhoneNumber_ThrowsFormatException(string phoneNumber)
	{
		CapturingRestClient restClient = new();
		OpsRotaPlusPhoneCallNotificationService service = CreateService(restClient);

		await Assert.ThrowsAsync<FormatException>(
			() => service.MakePhoneCallAsync(phoneNumber, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Empty(restClient.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MakePhoneCallAsync_WithAPlainMessage_SendsItInsideASayVerb()
	{
		CapturingRestClient restClient = new();
		OpsRotaPlusPhoneCallNotificationService service = CreateService(restClient);

		string? callId = await service.MakePhoneCallAsync(PHONE_NUMBER, "Disk almost full", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("CA00000000000000000000000000000001", callId);
		Assert.Equal("<Response><Say>Disk almost full</Say></Response>", restClient.PostedTwiml);
	}

	[Theory]
	[InlineData("a < b & c")]
	[InlineData("</Say><Redirect>https://evil.example/</Redirect><Say>")]
	[InlineData("<Response><Hangup/></Response>")]
	[InlineData("fish & chips > everything")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MakePhoneCallAsync_WithMarkupInTheMessage_SendsItEscapedAsText(string message)
	{
		CapturingRestClient restClient = new();
		OpsRotaPlusPhoneCallNotificationService service = CreateService(restClient);

		await service.MakePhoneCallAsync(PHONE_NUMBER, message, TestContext.Current.CancellationToken).ConfigureAwait(true);

		XElement response = XElement.Parse(restClient.PostedTwiml!);
		Assert.Equal("Response", response.Name.LocalName);
		XElement say = Assert.Single(response.Elements());
		Assert.Equal("Say", say.Name.LocalName);
		Assert.Empty(say.Elements());
		Assert.Equal(message, say.Value);
	}

	/// <summary>
	/// Answers every request with a queued call and keeps the requests for inspection.
	/// </summary>
	private sealed class CapturingRestClient : ITwilioRestClient
	{
		public List<Twilio.Http.Request> Requests { get; } = [];

		/// <summary>Gets the <c>Twiml</c> form parameter of the last request, or <see langword="null"/> when none carried one.</summary>
		public string? PostedTwiml => Requests
			.SelectMany(request => request.PostParams)
			.Where(parameter => parameter.Key == "Twiml")
			.Select(parameter => parameter.Value)
			.LastOrDefault();

		public string AccountSid => "ACplaceholder";

		public string Region => string.Empty;

		public Twilio.Http.HttpClient HttpClient => throw new NotSupportedException();

		public Twilio.Http.Response Request(Twilio.Http.Request request)
		{
			Requests.Add(request);

			return new Twilio.Http.Response(System.Net.HttpStatusCode.Created, """{"sid":"CA00000000000000000000000000000001","status":"queued"}""");
		}

		public Task<Twilio.Http.Response> RequestAsync(Twilio.Http.Request request) => Task.FromResult(Request(request));
	}
}
