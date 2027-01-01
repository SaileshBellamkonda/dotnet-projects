// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.AgentDotNet.Execution.Hooks;

/// <summary>
/// Tests for <see cref="StopHook"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StopHookTests
{
	[Theory]
	[InlineData("""{"hook_event_name":"Stop","cwd":"/work","stop_hook_active":true}""", true, "/work")]
	[InlineData("""{"stop_hook_active":false,"cwd":""}""", false, null)]
	[InlineData("{}", false, null)]
	public void Parse_HookInput_ReadsTheGuardAndTheFolder(string json, bool active, string? directory)
	{
		Assert.Equal(new StopHookInput(active, directory), StopHook.Parse(json));
	}

	[Theory]
	[InlineData("")]
	[InlineData("[]")]
	[InlineData("not json")]
	public void Parse_NotAnObject_IsNull(string json)
	{
		Assert.Null(StopHook.Parse(json));
	}

	[Fact]
	public void Block_LongReason_IsCappedBlockDecision()
	{
		using JsonDocument output = JsonDocument.Parse(StopHook.Block(new string('x', 20000)));

		Assert.Equal("block", output.RootElement.GetProperty("decision").GetString());
		Assert.InRange(output.RootElement.GetProperty("reason").GetString()!.Length, 8000, 8010);
	}

	[Fact]
	public void Notify_Message_HasNoDecision()
	{
		using JsonDocument output = JsonDocument.Parse(StopHook.Notify("unknown"));

		Assert.Equal("unknown", output.RootElement.GetProperty("systemMessage").GetString());
		Assert.False(output.RootElement.TryGetProperty("decision", out _));
	}
}
