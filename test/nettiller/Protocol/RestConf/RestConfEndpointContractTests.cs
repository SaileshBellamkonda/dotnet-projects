// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The endpoint contract for RESTCONF. The scenarios that do not apply are skipped with their reason and are
/// pinned by <see cref="RestConfHarnessCapabilityTests"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The base class disposes the harness of each scenario.")]
public sealed class RestConfEndpointContractTests : EndpointContractTests
{
	private const string HOST = "device.invalid";

	protected override ValueTask<IEndpointContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IEndpointContractHarness>(new RestConfContractHarness());

	/// <summary>
	/// Verifies that a connect that fails gives the slot of the device back, for each kind of call of the client that connects. No scenario of the contract connects again after a failed connect.
	/// </summary>
	/// <param name="call">The call that fails.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("open")]
	[InlineData("probe")]
	[InlineData("get")]
	public async Task AFailedConnect_GivesTheSlotBack(string call)
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		await using RestConfContractHarness harness = new();
		DeviceTarget device = harness.Target(HOST);

		// The same device key, so the same slot, and a host that no connection can be made to.
		DeviceTarget unreachable = device with { Host = "not a host" };

		switch (call)
		{
			case "open":
				_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => harness.Client.OpenAsync(unreachable, token));
				break;
			case "probe":
				Assert.False((await harness.Client.ProbeAsync(unreachable, token)).Connected);
				break;
			default:
				_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => harness.Client.GetAsync(unreachable, new() { Path = "ietf-interfaces:interfaces" }, token));
				break;
		}

		await using DeviceEndpointLease lease = await harness.Client.OpenAsync(device, token);
		Assert.Equal(HOST, lease.Endpoint.Host);
	}
}
