// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>Hermetic tests (no Docker) of the parts of <see cref="NetemProbe"/> and <see cref="BastionLab"/> that decide a skip or build an address, so a wrong skip decision cannot hide in a test that never runs on this machine.</summary>
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetemProbeTests
{
	/// <summary>Verifies that the average round trip is read from the summary line of BusyBox's and iputils' <c>ping</c>.</summary>
	[Theory]
	[InlineData("PING 192.0.2.1 (192.0.2.1): 56 data bytes\n64 bytes from 192.0.2.1: seq=0 ttl=64 time=0.092 ms\n\n--- 192.0.2.1 ping statistics ---\n3 packets transmitted, 3 packets received, 0% packet loss\nround-trip min/avg/max = 0.075/0.092/0.110 ms\n", 0.092)]
	[InlineData("--- 192.0.2.1 ping statistics ---\n3 packets transmitted, 3 received, 0% packet loss, time 2038ms\nrtt min/avg/max/mdev = 0.045/0.052/0.063/0.007 ms\n", 0.052)]
	[InlineData("round-trip min/avg/max = 200.512/201.250/203.001 ms", 201.250)]
	public void ParseAverageRoundTripMilliseconds_ReadsTheAverageOfAPingSummary(string output, double expected)
	{
		// Act
		double? average = NetemProbe.ParseAverageRoundTripMilliseconds(output);

		// Assert
		Assert.Equal(expected, average);
	}

	/// <summary>Verifies that output without a summary line (every probe lost, or no output) has no average.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("PING 192.0.2.1 (192.0.2.1): 56 data bytes\n\n--- 192.0.2.1 ping statistics ---\n3 packets transmitted, 0 packets received, 100% packet loss\n")]
	[InlineData("ping: sendto: Network is unreachable")]
	public void ParseAverageRoundTripMilliseconds_WithoutASummaryLine_ReturnsNull(string? output)
	{
		// Act & Assert
		Assert.Null(NetemProbe.ParseAverageRoundTripMilliseconds(output));
	}

	/// <summary>Verifies that the long runs of white space containerlab pads its error text with are collapsed, so a skip reason reads as one line.</summary>
	[Fact]
	public void Compact_CollapsesRunsOfWhiteSpaceToOneSpace()
	{
		// Act & Assert
		Assert.Equal("ERROR Invalid argument \"bogus\" for \"--delay\" flag", NetemProbe.Compact("   ERROR \r\n          Invalid argument \"bogus\"\tfor \"--delay\"   flag \n"));
	}

	/// <summary>Verifies the rule that a link counts as impaired only when the round trip rose by at least half the delay.</summary>
	[Theory]
	[InlineData(0.1, 200.2, 200, true)]
	[InlineData(0.1, 100.1, 200, true)]
	[InlineData(0.1, 99.9, 200, false)]
	[InlineData(0.1, 0.3, 200, false)]
	[InlineData(50.0, 149.9, 200, false)]
	[InlineData(50.0, 150.0, 200, true)]
	public void RoundTripRose_RequiresAtLeastHalfTheDelay(double baseline, double impaired, int delay, bool expected)
	{
		// Act & Assert
		Assert.Equal(expected, NetemProbe.RoundTripRose(baseline, impaired, delay));
	}

	/// <summary>Verifies that each link of a bastion lab has its own interface and its own <c>/30</c>, with the bastion first and the device second, and that no two links share an address.</summary>
	[Fact]
	public void LinkAddressing_GivesEveryLinkItsOwnSubnetAndInterface()
	{
		// Act
		string[] bastions = [.. Enumerable.Range(0, 4).Select(BastionLab.BastionAddress)];
		string[] devices = [.. Enumerable.Range(0, 4).Select(BastionLab.DeviceAddress)];

		// Assert
		Assert.Equal(["192.0.2.1", "192.0.2.5", "192.0.2.9", "192.0.2.13"], bastions);
		Assert.Equal(["192.0.2.2", "192.0.2.6", "192.0.2.10", "192.0.2.14"], devices);
		Assert.Equal(8, bastions.Concat(devices).Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(["eth1", "eth2", "eth3", "eth4"], Enumerable.Range(0, 4).Select(BastionLab.Interface));
	}
}
