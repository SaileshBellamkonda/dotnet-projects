// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

public sealed partial class MikroTikLiveTests
{
	/// <summary>
	/// Verifies a command with a <c>where</c> filter on an interface that the row creates: the filtered listing holds that interface alone, and the unfiltered listing holds it next to <c>ether1</c>, so the
	/// filter is what reduced it. The bridge is removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Where_OnALabCreatedBridge_ListsOnlyThatInterface()
	{
		// Arrange
		const string BRIDGE = "nt-live-where";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult filtered;
		CommandResult all;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				_ = await session.SendConfigAsync([$"/interface bridge add name={BRIDGE}"], _send, limit.Token);
				filtered = await session.SendCommandAsync(INTERFACE_BY_NAME + BRIDGE, null, limit.Token);
				all = await session.SendCommandAsync(INTERFACES, null, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, RemoveBridge(BRIDGE));
		}

		// Assert
		string item = Assert.Single(RouterOsListing.Items(filtered.Output));
		Assert.Equal(BRIDGE, RouterOsListing.NameOf(item));
		Assert.Contains("type=bridge", item, StringComparison.Ordinal);
		Assert.Equal(OperationalPrompt, filtered.Prompt);
		string[] names = [.. RouterOsListing.Items(all.Output).Select(static line => RouterOsListing.NameOf(line) ?? string.Empty)];
		Assert.Contains("ether1", names);
		Assert.Contains(BRIDGE, names);
	}

	/// <summary>
	/// Verifies the administrative state of a bridge that the row creates, from the flags of its line in the terse listing: running (<c>R</c>) when created, disabled (<c>X</c>, not running) after
	/// <c>/interface disable</c>, and running again after <c>/interface enable</c>. The bridge is removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PortState_OfALabCreatedBridge_FollowsDisableAndEnable()
	{
		// Arrange
		const string BRIDGE = "nt-live-pbr";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		string? created;
		string? disabled;
		string? enabled;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				_ = await session.SendConfigAsync([$"/interface bridge add name={BRIDGE}"], _send, limit.Token);
				created = await PollAsync(token => FlagsAsync(session, BRIDGE, token), static flags => flags == "R", _stateSettles, limit.Token);
				_ = await session.SendConfigAsync([$"/interface disable {BRIDGE}"], _send, limit.Token);
				disabled = await PollAsync(token => FlagsAsync(session, BRIDGE, token), static flags => flags == "X", _stateSettles, limit.Token);
				_ = await session.SendConfigAsync([$"/interface enable {BRIDGE}"], _send, limit.Token);
				enabled = await PollAsync(token => FlagsAsync(session, BRIDGE, token), static flags => flags == "R", _stateSettles, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, RemoveBridge(BRIDGE));
		}

		// Assert
		Assert.Equal("R", created);
		Assert.Equal("X", disabled);
		Assert.Equal("R", enabled);
	}

	/// <summary>
	/// Verifies the administrative state of a VLAN on a bridge that the row creates: the same flags as the bridge show after the VLAN is created, disabled and enabled. The VLAN and the bridge are removed in a
	/// <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PortState_OfAVlanOnALabCreatedBridge_FollowsDisableAndEnable()
	{
		// Arrange
		const string BRIDGE = "nt-live-vbr";
		const string VLAN = "nt-live-vl";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		string? created;
		string? disabled;
		string? enabled;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				_ = await session.SendConfigAsync([$"/interface bridge add name={BRIDGE}", $"/interface vlan add name={VLAN} vlan-id=99 interface={BRIDGE}"], _send, limit.Token);
				created = await PollAsync(token => FlagsAsync(session, VLAN, token), static flags => flags == "R", _stateSettles, limit.Token);
				_ = await session.SendConfigAsync([$"/interface disable {VLAN}"], _send, limit.Token);
				disabled = await PollAsync(token => FlagsAsync(session, VLAN, token), static flags => flags == "X", _stateSettles, limit.Token);
				_ = await session.SendConfigAsync([$"/interface enable {VLAN}"], _send, limit.Token);
				enabled = await PollAsync(token => FlagsAsync(session, VLAN, token), static flags => flags == "R", _stateSettles, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend([$"/interface vlan remove [find name={VLAN}]", $"/interface bridge remove [find name={BRIDGE}]"], _send));
		}

		// Assert
		Assert.Equal("R", created);
		Assert.Equal("X", disabled);
		Assert.Equal("R", enabled);
	}

	/// <summary>Verifies that RouterOS prints nothing for an interface it does not have: the filtered listing of an unknown name is empty, with no error and the usual prompt.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PortState_OfAnUnknownName_PrintsNothing()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult result = await live.Client.SendCommandAsync(router.Target, INTERFACE_BY_NAME + "nt-live-absent", null, limit.Token);

		// Assert
		Assert.Equal(string.Empty, result.Output.Trim());
		Assert.Equal(OperationalPrompt, result.Prompt);
	}
}
