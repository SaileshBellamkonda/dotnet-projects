// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Collections.Frozen;

using GoldBull.Ssh.Server.TestKit;

namespace GoldBull.Ssh.Server.Policy.Doubles;

/// <summary>The tests that do not run over two processes, each with why.</summary>
internal static class RemoteExclusions
{
	private const string SFTP =
		"Not supported when separated: SFTP is served for operating system accounts only.";
	private const string ALGORITHMS =
		"The test registers algorithms of its own, which the program of the network process does not have.";
	private const string CLOCK =
		"The test drives the server's clock by hand, which the network process does not share.";
	private const string HANDLER =
		"The test looks into a handler of its own, which runs in the network process, where a stand-in of the same name takes its place.";

	private static readonly FrozenDictionary<string, string> Reasons = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["PathPolicyTests.AllowRuleWithoutOperations_AllowsEveryOneAndOneWithoutAFolderStopsTheStart"] = SFTP,
		["PathPolicyTests.PathOutsideTheRuleFolder_IsDenied"] = SFTP,
		["PathPolicyTests.FileUploadedIntoTheHomeFolder_DoesNotAddKeys"] = SFTP,
		["PathPolicyTests.RenamingAFolderAboveARestrictedOne_IsDeniedOverSftp"] = SFTP,
		["PathPolicyTests.LinkThatLeavesTheRuleFolder_IsDenied"] = SFTP,
		["ApprovalTests.HeldPath_IsReadOnlyWithTheAcceptanceOfSomeoneElse"] = SFTP,
		["ApprovalTests.HeldPathWithoutAnApprover_IsDenied"] = SFTP,
		["ApprovalTests.HoldOfARestriction_GrantsNothing"] = SFTP,
		["CommandPolicyTests.SubsystemAndPath_AreAskedOnceWithUserAndValue"] = SFTP,
		["CommandPolicyTests.NoPathRule_DeniesAnOpenAndRecordsTheDenial"] = SFTP,
		["AddressListTests.DeniedConnections_CostNoKeyExchangeAndNoLookup"] = ALGORITHMS,
		["TransportLimitTests.HandshakeMemory_IsBounded"] = ALGORITHMS,
		["TransportLimitTests.IgnorePackets_CountTowardTheRekeyByteLimit"] = ALGORITHMS,
		["TransportLimitTests.ClientThatStalls_IsDroppedAtTheHandshakeTimeout"] = CLOCK,
		["TransportLimitTests.PeerReExchangesBackToBack_AreLimited"] = CLOCK,
		["CommandPolicyTests.ChannelData_ResetsTheIdleLimitAndKeepalivesDoNot"] = CLOCK,
		["TransportLimitTests.PendingGlobalRequests_AreHeldAndAnsweredInOrder"] = HANDLER,
		["TransportLimitTests.GlobalRequestsWithoutReply_AreBoundedToo"] = HANDLER,
		["TransportLimitTests.DataPastAWindow_EndsTheConnectionAndGrantsStayBounded"] = HANDLER,
		["TransportLimitTests.DataOnAllChannels_StaysWithinTheBuffer"] = HANDLER,
		["TransportLimitTests.ClosedChannel_FreesItsSlotOnlyOnceBothSidesClosed"] = HANDLER,
	}.ToFrozenDictionary(StringComparer.Ordinal);

	/// <summary>Skips the test that runs, when the run is over two processes and it is one of these.</summary>
	public static void SkipTheRunningTest()
	{
		if (SeparatedTestServers.Asked
			&& TestContext.Current.TestCase is { TestClassName: { } type, TestMethodName: { } method }
			&& Reasons.TryGetValue(type[(type.LastIndexOf('.') + 1)..] + "." + method, out string? reason))
		{
			Assert.Skip(reason);
		}
	}
}
