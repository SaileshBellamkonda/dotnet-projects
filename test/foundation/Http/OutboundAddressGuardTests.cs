// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Http;

// Which addresses are blocked. The classes come from the IANA registries, read on 2026-12-25:
// [4] https://www.iana.org/assignments/iana-ipv4-special-registry (updated 2026-12-08)
// [6] https://www.iana.org/assignments/iana-ipv6-special-registry (updated 2025-10-09)
// [S] https://www.iana.org/assignments/ipv6-address-space: only 2000::/3 is global unicast, what lies outside it and outside the rows of [6] is reserved
// [M] https://www.iana.org/assignments/multicast-addresses (224.0.0.0/4, RFC 5771); ff00::/8 is multicast in [S]
// An IPv6 address that carries an IPv4 address is judged by the carried one: IPv4 mapped (::ffff:0:0/96, [6]), the NAT64 well-known prefix (64:ff9b::/96,
// RFC 6052, the IPv4 address in the last 32 bits) and 6to4 (2002::/16, RFC 3056, the IPv4 address in bits 16 to 47).
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OutboundAddressGuardTests
{
	[Theory]
	// "This network" and "this host" [4]; a connection to 0.0.0.0 reaches the local host on Linux, so neither option opens it.
	[InlineData("0.0.0.0")]
	[InlineData("0.1.2.3")]
	[InlineData("0.255.255.255")]
	// Link local, 169.254.0.0/16 [4], with the metadata services of AWS, Google, Azure and Oracle at 169.254.169.254 and the EKS pod identity agent at
	// 169.254.170.23 (the vendor pages below).
	[InlineData("169.254.0.1")]
	[InlineData("169.254.169.254")]
	[InlineData("169.254.170.23")]
	[InlineData("169.254.255.254")]
	// Metadata and platform services outside link local, each from its vendor.
	// Alibaba Cloud, in the shared address space: https://www.alibabacloud.com/help/en/ecs/user-guide/view-instance-metadata
	[InlineData("100.100.100.200")]
	// Azure platform services, a public address: https://learn.microsoft.com/en-us/azure/virtual-network/what-is-ip-address-168-63-129-16
	[InlineData("168.63.129.16")]
	// AWS instance metadata, unique local: https://docs.aws.amazon.com/AWSEC2/latest/UserGuide/instancedata-data-retrieval.html
	[InlineData("fd00:ec2::254")]
	// AWS EKS pod identity, unique local: https://docs.aws.amazon.com/eks/latest/userguide/pod-id-agent-setup.html
	[InlineData("fd00:ec2::23")]
	// Google Cloud metadata, unique local: https://cloud.google.com/compute/docs/metadata/querying-metadata
	[InlineData("fd20:ce::254")]
	// Oracle Cloud metadata, unique local: https://docs.oracle.com/en-us/iaas/Content/Compute/Tasks/gettingmetadata.htm
	[InlineData("fd00:c1::a9fe:a9fe")]
	// IETF protocol assignments, 192.0.0.0/24, but for the two that [4] calls globally reachable.
	[InlineData("192.0.0.1")]
	[InlineData("192.0.0.8")]
	[InlineData("192.0.0.170")]
	// Documentation, the 6a44 relay, benchmarking, reserved and limited broadcast [4].
	[InlineData("192.0.2.1")]
	[InlineData("198.51.100.1")]
	[InlineData("203.0.113.1")]
	[InlineData("192.88.99.2")]
	[InlineData("198.18.0.1")]
	[InlineData("198.19.255.254")]
	[InlineData("240.0.0.1")]
	[InlineData("255.255.255.254")]
	[InlineData("255.255.255.255")]
	// Multicast [M].
	[InlineData("224.0.0.1")]
	[InlineData("239.255.255.255")]
	[InlineData("ff02::1")]
	[InlineData("ff05::2")]
	[InlineData("ff0e::1")]
	// Unspecified and link local [6].
	[InlineData("::")]
	[InlineData("fe80::1")]
	[InlineData("fe80::1%3")]
	[InlineData("fe80::a9fe:a9fe")]
	[InlineData("febf:ffff::1")]
	// Discard only, the dummy prefix, IETF protocol assignments with Teredo and the deprecated ORCHID, benchmarking, documentation and SRv6 [6].
	[InlineData("100::1")]
	[InlineData("100:0:0:1::1")]
	[InlineData("2001::1")]
	[InlineData("2001:2::1")]
	[InlineData("2001:10::1")]
	[InlineData("2001:100::1")]
	[InlineData("2001:db8::1")]
	[InlineData("3fff::1")]
	[InlineData("5f00::1")]
	// Reserved [S]: the former site local prefix (RFC 3879), IPv4 compatible and IPv4 translated addresses, and space that is not assigned.
	[InlineData("fec0::1")]
	[InlineData("::7f00:1")]
	[InlineData("::a9fe:a9fe")]
	[InlineData("::ffff:0:7f00:1")]
	[InlineData("4000::1")]
	[InlineData("e000::1")]
	// The local use NAT64 prefix, 64:ff9b:1::/48 [6]: its operator chooses where in an address the IPv4 address stands (RFC 6052), so it cannot be read.
	[InlineData("64:ff9b:1::a9fe:a9fe")]
	[InlineData("64:ff9b:1::808:808")]
	// The carried forms of blocked addresses: mapped, NAT64 and 6to4.
	[InlineData("::ffff:0.0.0.0")]
	[InlineData("::ffff:169.254.169.254")]
	[InlineData("::ffff:100.100.100.200")]
	[InlineData("::ffff:168.63.129.16")]
	[InlineData("::ffff:224.0.0.1")]
	[InlineData("::ffff:255.255.255.255")]
	[InlineData("64:ff9b::a9fe:a9fe")]
	[InlineData("64:ff9b::6464:64c8")]
	[InlineData("64:ff9b::a83f:8110")]
	[InlineData("64:ff9b::e000:1")]
	[InlineData("2002:a9fe:a9fe::1")]
	[InlineData("2002:6464:64c8::1")]
	[InlineData("2002:a83f:8110::1")]
	[InlineData("2002:e000:1::1")]
	public void IsBlocked_AnAddressThatNoOptionOpens_IsBlocked(string address)
	{
		Assert.True(IsBlocked(address));
		Assert.True(IsBlocked(address, allowPrivate: true, allowLoopback: true));
	}

	[Theory]
	// Private use, RFC 1918, and the shared address space of carrier grade NAT, 100.64.0.0/10 [4].
	[InlineData("10.0.0.1")]
	[InlineData("10.255.255.255")]
	[InlineData("172.16.0.1")]
	[InlineData("172.31.255.255")]
	[InlineData("192.168.0.1")]
	[InlineData("100.64.0.1")]
	[InlineData("100.100.100.199")]
	[InlineData("100.100.100.201")]
	[InlineData("100.127.255.254")]
	// Unique local, fc00::/7 [6], beside the metadata addresses inside it.
	[InlineData("fc00::1")]
	[InlineData("fd00:ec2::1")]
	[InlineData("fd20:ce::1")]
	[InlineData("fdff::1")]
	// The carried forms.
	[InlineData("::ffff:10.0.0.1")]
	[InlineData("64:ff9b::a00:1")]
	[InlineData("2002:a00:1::1")]
	[InlineData("2002:c0a8:1::1")]
	public void IsBlocked_APrivateAddress_IsOpenedByAllowPrivateAlone(string address)
	{
		Assert.True(IsBlocked(address));
		Assert.True(IsBlocked(address, allowLoopback: true));
		Assert.False(IsBlocked(address, allowPrivate: true));
	}

	[Theory]
	// Loopback, 127.0.0.0/8 [4] and ::1 [6], and the carried forms.
	[InlineData("127.0.0.1")]
	[InlineData("127.255.255.254")]
	[InlineData("::1")]
	[InlineData("::ffff:127.0.0.1")]
	[InlineData("64:ff9b::7f00:1")]
	[InlineData("2002:7f00:1::1")]
	public void IsBlocked_ALoopbackAddress_IsOpenedByAllowLoopbackAlone(string address)
	{
		Assert.True(IsBlocked(address));
		Assert.True(IsBlocked(address, allowPrivate: true));
		Assert.False(IsBlocked(address, allowLoopback: true));
	}

	[Theory]
	// Public addresses, among them the neighbours of the blocked ranges.
	[InlineData("1.1.1.1")]
	[InlineData("8.8.8.8")]
	[InlineData("9.255.255.255")]
	[InlineData("11.0.0.1")]
	[InlineData("100.63.255.255")]
	[InlineData("100.128.0.1")]
	[InlineData("126.255.255.255")]
	[InlineData("128.0.0.1")]
	[InlineData("168.63.129.15")]
	[InlineData("168.63.129.17")]
	[InlineData("169.253.255.255")]
	[InlineData("169.255.0.1")]
	[InlineData("172.15.255.255")]
	[InlineData("172.32.0.1")]
	[InlineData("192.167.255.255")]
	[InlineData("192.169.0.1")]
	[InlineData("198.17.255.255")]
	[InlineData("198.20.0.1")]
	[InlineData("223.255.255.255")]
	// Special purpose and still globally reachable [4].
	[InlineData("192.0.0.9")]
	[InlineData("192.0.0.10")]
	[InlineData("192.31.196.1")]
	[InlineData("192.52.193.1")]
	[InlineData("192.175.48.1")]
	// Global unicast, and the rows of [6] that are globally reachable.
	[InlineData("2001:200::1")]
	[InlineData("2606:4700:4700::1111")]
	[InlineData("2a00:1450:4001::1")]
	[InlineData("2001:1::1")]
	[InlineData("2001:1::2")]
	[InlineData("2001:1::3")]
	[InlineData("2001:3::1")]
	[InlineData("2001:4:112::1")]
	[InlineData("2001:20::1")]
	[InlineData("2001:30::1")]
	[InlineData("2620:4f:8000::1")]
	// The carried forms of a public address.
	[InlineData("::ffff:8.8.8.8")]
	[InlineData("64:ff9b::808:808")]
	[InlineData("2002:808:808::1")]
	public void IsBlocked_APublicAddress_IsNotBlocked(string address)
	{
		Assert.False(IsBlocked(address));
		Assert.False(IsBlocked(address, allowPrivate: true, allowLoopback: true));
	}

	private static bool IsBlocked(string address, bool allowPrivate = false, bool allowLoopback = false) =>
		OutboundAddressGuard.IsBlocked(IPAddress.Parse(address), new OutboundAddressGuardOptions { AllowPrivate = allowPrivate, AllowLoopback = allowLoopback });
}
