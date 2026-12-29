// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.Ftp.Internal;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>
/// How live sessions write one host name, which keeps their TLS sessions apart. Each test takes names of its own, since what is held is shared by
/// the whole process.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostSpellingTests
{
	[Fact]
	public void Take_WhileANameIsHeld_WritesItAnotherWay()
	{
		using HostSpelling first = HostSpelling.Take("first.spelling.test");
		using HostSpelling second = HostSpelling.Take("first.spelling.test");

		// A server is often configured under one name in more than one case
		using HostSpelling third = HostSpelling.Take("FIRST.spelling.test");

		Assert.Equal("first.spelling.test", first.Spelled);
		Assert.Equal(3, new HashSet<string>([first.Spelled, second.Spelled, third.Spelled], StringComparer.Ordinal).Count);
		Assert.All([second.Spelled, third.Spelled], static spelled => Assert.Equal("first.spelling.test", spelled, ignoreCase: true));
	}

	[Fact]
	public void Take_AfterANameIsReleased_WritesItAsConfigured()
	{
		HostSpelling first = HostSpelling.Take("released.spelling.test");
		using HostSpelling second = HostSpelling.Take("released.spelling.test");

		first.Dispose();
		first.Dispose();
		using HostSpelling third = HostSpelling.Take("released.spelling.test");
		using HostSpelling fourth = HostSpelling.Take("released.spelling.test");

		Assert.Equal("released.spelling.test", third.Spelled);
		Assert.NotEqual(second.Spelled, fourth.Spelled);
		Assert.NotEqual(third.Spelled, fourth.Spelled);
	}

	[Theory]
	[InlineData("192.0.2.10")]
	[InlineData("2001:db8::a")]
	public void Take_AnIpAddress_LeavesItAsItIs(string address)
	{
		using HostSpelling first = HostSpelling.Take(address);
		using HostSpelling second = HostSpelling.Take(address);

		Assert.Equal((address, address), (first.Spelled, second.Spelled));
	}

	// One letter has two spellings; a third session shares one of them rather than waiting
	[Fact]
	public void Take_WhenEverySpellingIsHeld_SharesOne()
	{
		using HostSpelling first = HostSpelling.Take("1.q");
		using HostSpelling second = HostSpelling.Take("1.q");
		using HostSpelling third = HostSpelling.Take("1.q");

		Assert.Equal(("1.q", "1.Q"), (first.Spelled, second.Spelled));
		Assert.Contains(third.Spelled, (string[])["1.q", "1.Q"]);
	}
}
