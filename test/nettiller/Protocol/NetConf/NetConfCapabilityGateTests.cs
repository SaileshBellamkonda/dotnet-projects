// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Each operation or option and the capability it needs (RFC 6241 sections 7.2, 7.3, 8.3 to 8.9). <c>:confirmed-commit:1.0</c> has no <c>persist</c> (section 8.4 names 1.1 for it), so only 1.1 is taken.
/// </summary>
public sealed class NetConfCapabilityGateTests
{
	private static readonly Dictionary<string, (Action<NetConfCapabilities> Require, string[] Needed, string Name)> _rows = new(StringComparer.Ordinal)
	{
		["candidate datastore"] = (static held => NetConfCapabilityGate.RequireDatastore(held, NetConfDatastore.Candidate), ["candidate:1.0"], "candidate"),
		["startup datastore"] = (static held => NetConfCapabilityGate.RequireDatastore(held, NetConfDatastore.Startup), ["startup:1.0"], "startup"),
		["xpath filter"] = (NetConfCapabilityGate.RequireXPath, ["xpath:1.0"], "xpath"),
		["validate"] = (NetConfCapabilityGate.RequireValidate, ["validate:1.1"], "validate"),
		["confirmed commit"] = (NetConfCapabilityGate.RequireConfirmedCommit, ["candidate:1.0", "confirmed-commit:1.1"], "confirmed-commit"),
		["edit of running"] = (static held => Edit(held, new() { ConfigXml = "<a/>", Target = NetConfDatastore.Running }), ["writable-running:1.0"], "writable-running"),
		["edit of candidate"] = (static held => Edit(held, new() { ConfigXml = "<a/>" }), ["candidate:1.0"], "candidate"),
		["test-option"] = (static held => Edit(held, new() { ConfigXml = "<a/>", TestOption = NetConfTestOption.Set }), ["candidate:1.0", "validate:1.1"], "validate"),
		["validate before commit"] = (static held => Edit(held, new() { ConfigXml = "<a/>", Validate = true }), ["candidate:1.0", "validate:1.1"], "validate"),
		["rollback-on-error"] = (static held => Edit(held, new() { ConfigXml = "<a/>", ErrorOption = NetConfErrorOption.RollbackOnError }), ["candidate:1.0", "rollback-on-error:1.0"], "rollback-on-error"),
		["save to startup"] = (static held => Edit(held, new() { ConfigXml = "<a/>", SaveToStartup = true }), ["candidate:1.0", "startup:1.0"], "startup"),
	};

	private static void Edit(NetConfCapabilities held, NetConfEditRequest request) => NetConfCapabilityGate.RequireEdit(held, request);

	public static TheoryData<string> Rows => [.. _rows.Keys];

	/// <summary>With the capabilities the row passes; without the last one it is refused with a message that names it.</summary>
	/// <param name="row">The row.</param>
	[Theory]
	[MemberData(nameof(Rows))]
	public void EachRow_NeedsItsCapability(string row)
	{
		(Action<NetConfCapabilities> require, string[] needed, string name) = _rows[row];

		require(NetConfTestCapabilities.Of(needed));
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => require(NetConfTestCapabilities.Of(needed[..^1])));

		Assert.Equal($"The NETCONF server does not advertise the {name} capability.", failure.Message);
	}

	/// <summary>The older confirmed commit is not enough.</summary>
	[Fact]
	public void ConfirmedCommit10_IsNotTaken() =>
		Assert.Throws<DeviceUnsupportedException>(() => NetConfCapabilityGate.RequireConfirmedCommit(NetConfTestCapabilities.Of("candidate:1.0", "confirmed-commit:1.0")));
}
