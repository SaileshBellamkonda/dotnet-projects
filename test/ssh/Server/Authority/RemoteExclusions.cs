// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>The tests that do not run over <see cref="ServerAuthorityKind.Remote"/>, each with why.</summary>
internal static class RemoteExclusions
{
	// What a separated server does not have yet.
	private const string GIVEN_CARRIER = "Not supported when separated: a carrier that a caller hands to the server is refused.";
	private const string HOSTED =
		"Not supported when separated: a handler of a consumer that hosts sessions itself runs in the network process, and the monitor keeps only the sessions of the resume package.";
	private const string SERVER_REQUEST = "Not supported when separated: the server's process sends the client no global request of its own.";
	private const string PASSWORD_LENGTH = "Not supported when separated: the monitor takes a password of at most 4096 bytes.";
	private const string TELEMETRY =
		"Not supported when separated: what the network side measures and traces stays in the network process, and the monitor traces no authentication.";

	// What the test cannot reach from its own process; the server does run it.
	private const string HANDLER =
		"The test looks into a handler or an extension of its own, which runs in the network process, where a stand-in of the same name takes its place.";
	private const string CLOCK = "The test drives the server's clock by hand, which the network process does not share.";
	private const string HELD_LOG =
		"The test holds the server at the login's log entry to look between it and the success; the monitor writes that entry before it answers, so the client waits with it.";

	private static readonly FrozenDictionary<string, string> Reasons = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		[Name<CarrierServerTests>("GivenCarrier_IsServed_AndItsConnectionReturnedAndListed")] = GIVEN_CARRIER,
		[Name<CarrierServerTests>("StoppedServer_EndsWhatItServes_AndTakesNoMore")] = GIVEN_CARRIER,
		[Name<CarrierServerTests>("ClientThatLeavesWithoutAuthenticating_FailsTheCall")] = GIVEN_CARRIER,
		[Name<CarrierServerTests>("CancelBeforeAuthentication_EndsTheConnection")] = GIVEN_CARRIER,
		[Name<CarrierServerTests>("CarrierBeyondTheUnauthenticatedLimit_IsRefused")] = GIVEN_CARRIER,
		[Name<AuthorityLimitTests>("Attach_OfADroppedConnectionsSession_MovesItOnce")] = HOSTED,
		[Name<HandlerRoleTests>("ServerTheJumpHostConnectsTo_ReachesNoHandlerOfItsServer")] = SERVER_REQUEST,
		[Name<PasswordServerTests>("Password_VeryLong_IsCheckedAndADeclaredLengthBeyondThePacketDisconnects")] = PASSWORD_LENGTH,
		[Name<TelemetryContentTests>("Session_IsMeasuredAndTracedStepByStep")] = TELEMETRY,
		[Name<TelemetryContentTests>("ClientThatGivesUp_IsMeasuredAndTracedAsFailed")] = TELEMETRY,
		[Name<TelemetryContentTests>("KeyReExchange_IsCountedOnce")] = TELEMETRY,
		[Name<TelemetryContentTests>("Failures_OfPlugInsAndClients_AreNamedByTypeAndSayNothingElse")] = TELEMETRY,
		[Name<TelemetryContentTests>("ChannelOfAnotherType_IsCountedAsOther_WithHowItsOpenEnded")] = TELEMETRY,
		[Name<TelemetryCoverageTests>("ChannelAndKeyReExchange_EachAddToTheTelemetry")] = TELEMETRY,
		[Name<HostRegistrationTests>("Extension_ThatIsRegistered_IsAnnouncedToClients")] = HANDLER,
		[Name<ConnectionTests>("RequestHandlerOfAConsumer_IsToldOfTheRequestsItWasGivenOnly")] = HANDLER,
		[Name<RequestAuthorizationTests>("Subsystem_ThatFails_ClosesItsChannelAlone")] = HANDLER,
		[Name<RequestAuthorizationTests>("RequestHandler_OfTheConsumer_TakesThePlaceOfTheBuiltInOne")] = HANDLER,
		[Name<ServerSubsystemTests>("Subsystem_IsToldTheUserAndHowTheyAuthenticated")] = HANDLER,
		[Name<ServerSubsystemTests>("Subsystem_ReadsToTheEndOfTheInputAndAnswersOnTheSameStream")] = HANDLER,
		[Name<PreAuthenticationTests>("Handshake_ThatStalls_IsCutOffAndFreesItsPlace")] = CLOCK,
		[Name<AdmissionTests>("Login_IsRecordedAndItsPlaceFreeBeforeTheClientHearsOfSuccess")] = HELD_LOG,
	}.ToFrozenDictionary(StringComparer.Ordinal);

	/// <summary>Skips the test that runs, when it is one of these.</summary>
	public static void SkipTheRunningTest()
	{
		if (TestContext.Current.TestCase is { TestClassName: { } type, TestMethodName: { } method }
			&& Reasons.TryGetValue(type + "." + method, out string? reason))
		{
			Assert.Skip(reason);
		}
	}

	private static string Name<TTests>(string method) => typeof(TTests).FullName + "." + method;
}
