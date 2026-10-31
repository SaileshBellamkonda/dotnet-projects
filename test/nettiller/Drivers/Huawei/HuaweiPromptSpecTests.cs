// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Sessions;
using GoldBull.NetTiller.Testing;
using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Drivers.Huawei.Tests;

/// <summary>Tests which text a session takes for the prompt of a Huawei device, and the device name it learns from it.</summary>
public sealed class HuaweiPromptSpecTests
{
	[Theory]
	[InlineData("<HUAWEI>", "[~HUAWEI-aaa]", "<SWITCH>")]
	[InlineData("[HUAWEI]", "<HUAWEI>", "<SWITCH>")]
	[InlineData("[~HUAWEI]", "<HUAWEI>", "<SWITCH>")]
	[InlineData("[*HUAWEI]", "<HUAWEI>", "<SWITCH>")]
	[InlineData("HRP_M<HUAWEI>", "<HUAWEI>", "<SWITCH>")]
	[InlineData("[HUAWEI-GigabitEthernet0/0/1]", "[HUAWEI-GigabitEthernet0/0/1]", "<HUAWEI>")]
	[InlineData("HRP_S[*HUAWEI-ospf-1]", "[HUAWEI-ospf-1]", "<HUAWEI>")]
	public async Task ConnectAsyncBasePromptIsTheNameWithoutMarkers(string prompt, string ownLine, string otherLine)
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt).Emit("\r\n" + prompt);

		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, time);

		Assert.Equal("out", session.StripPrompt("out\n" + ownLine));
		Assert.Equal("out\n" + otherLine, session.StripPrompt("out\n" + otherLine));
	}

	[Theory]
	[InlineData("Total [3]", " entries")]
	[InlineData("[HUAWEI", "-aaa]\r\nentries")]
	public async Task SendCommandAsyncTextThatOnlyLooksLikeAPromptDoesNotEndTheReply(string first, string rest)
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, "<HUAWEI>").Emit("\r\n<HUAWEI>");
		_ = transport.On("display x\n", [new ScriptChunk("display x\r\n" + first), new ScriptChunk(rest + "\r\n<HUAWEI>", TimeSpan.FromSeconds(1))]);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, time);

		CommandResult result = await session.SendCommandAsync("display x", cancellationToken: TestSessions.Token);

		Assert.Contains("entries", result.Output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("return\n<HUAWEI>", true)]
	[InlineData("<~HUAWEI>\nInfo: done", true)]
	[InlineData("HRP_M<HUAWEI> ", true)]
	[InlineData("[~HUAWEI]", false)]
	[InlineData("see <HUAWEI>", false)]
	[InlineData("<HUAWEI> and more", false)]
	[InlineData("<HUAWEI", false)]
	[InlineData("hrp_m<HUAWEI>", false)]
	public void CommitSuccessPatternMatchesTheUserViewOnItsOwnLine(string reply, bool expected)
	{
		string pattern = Assert.Single(HuaweiVrpv8Platform.Descriptor.Commit.SuccessPatterns);

		Assert.Equal(expected, Regex.IsMatch(reply, pattern, RegexOptions.None, TimeSpan.FromSeconds(1)));
	}
}
