// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Snmp.Loopback;

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>
/// One behaviour of each client operation, not delivered yet. The agent answers nothing so far; its replies need the codec.
/// </summary>
[Trait("Category", "Pending")]
public sealed class SnmpClientPendingTests
{
	// sysDescr.0, sysObjectID.0 and the system group (RFC 3418).
	private static readonly SnmpOid _sysDescr = new("1.3.6.1.2.1.1.1.0");

	private static readonly SnmpOid _sysObjectId = new("1.3.6.1.2.1.1.2.0");

	private static readonly SnmpOid _system = new("1.3.6.1.2.1.1");

	// The community credentials of these tests need version 1 or 2c, which is not the default.
	private static SnmpClient Client(SnmpVersion version = SnmpVersion.V2c) => new() { Options = new() { DefaultVersion = version } };

	private static DeviceTarget Target(LoopbackSnmpAgent agent) => new("127.0.0.1", agent.EndPoint.Port, Credentials: new DeviceCredentials(Password: "public"));

	[Fact]
	public async Task GetAsync_ReturnsTheVariableAskedFor()
	{
		await using LoopbackSnmpAgent agent = new();

		IReadOnlyList<SnmpVarBind> result = await Client().GetAsync(Target(agent), [_sysDescr], TestContext.Current.CancellationToken);

		Assert.Equal(_sysDescr, Assert.Single(result).Oid);
	}

	[Fact]
	public async Task GetNextAsync_ReturnsTheVariableThatFollows()
	{
		await using LoopbackSnmpAgent agent = new();

		IReadOnlyList<SnmpVarBind> result = await Client().GetNextAsync(Target(agent), [_sysDescr], TestContext.Current.CancellationToken);

		Assert.Equal(_sysObjectId, Assert.Single(result).Oid);
	}

	[Fact]
	public async Task GetBulkAsync_AgainstAVersion1Target_IsDowngradedToGetNext()
	{
		await using LoopbackSnmpAgent agent = new();

		IReadOnlyList<SnmpVarBind> result = await Client(SnmpVersion.V1).GetBulkAsync(Target(agent), [_sysDescr], maxRepetitions: 5, cancellationToken: TestContext.Current.CancellationToken);

		// RFC 3584 section 4.2.1: one repetition only.
		Assert.Equal(_sysObjectId, Assert.Single(result).Oid);
	}

	[Fact]
	public async Task SetAsync_ReturnsWhatTheAgentAccepted()
	{
		await using LoopbackSnmpAgent agent = new();
		SnmpVarBind contact = new(new SnmpOid("1.3.6.1.2.1.1.4.0"), new SnmpValue("operator"));

		IReadOnlyList<SnmpVarBind> result = await Client().SetAsync(Target(agent), [contact], TestContext.Current.CancellationToken);

		Assert.Equal([contact], result);
	}

	[Fact]
	public async Task WalkAsync_ReturnsTheVariablesOfTheSubtree()
	{
		await using LoopbackSnmpAgent agent = new();
		List<SnmpOid> seen = [];

		await foreach (SnmpVarBind varBind in Client().WalkAsync(Target(agent), _system, TestContext.Current.CancellationToken))
		{
			seen.Add(varBind.Oid);
		}

		Assert.Contains(_sysDescr, seen);
	}

	[Fact]
	public async Task ProbeAsync_OfASilentAgent_IsNotConnected()
	{
		await using LoopbackSnmpAgent agent = new();

		DeviceProbeResult result = await Client().ProbeAsync(Target(agent), TestContext.Current.CancellationToken);

		Assert.False(result.Connected);
	}

	[Fact]
	public async Task DetectDeviceTypeAsync_AsksTheAgent()
	{
		await using LoopbackSnmpAgent agent = new();

		_ = await Client().DetectDeviceTypeAsync(Target(agent), TestContext.Current.CancellationToken);

		Assert.NotEqual(0, agent.RequestsSeen);
	}
}
