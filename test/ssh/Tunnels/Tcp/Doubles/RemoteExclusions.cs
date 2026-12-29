// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Collections.Frozen;

using GoldBull.Ssh.Server.TestKit;

namespace GoldBull.Ssh.Tunnels.Tcp.Doubles;

/// <summary>The tests that do not run over two processes, each with why.</summary>
internal static class RemoteExclusions
{
	private const string PROTOCOL =
		"The test registers a forwarding protocol of its own, which the program of the network process does not have.";

	private static readonly FrozenDictionary<string, string> Reasons = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["PrivateProtocolTests.SampleProtocol_CarriesDataThroughAChannelTheClientOpens"] = PROTOCOL,
		["PrivateProtocolTests.RegisteredPrivateType_CarriesData"] = PROTOCOL,
		["PrivateProtocolTests.SampleProtocolWithoutAPolicy_IsRefused"] = PROTOCOL,
		["PrivateProtocolTests.SampleProtocol_CarriesDataThroughAPortTheServerListensOn"] = PROTOCOL,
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
