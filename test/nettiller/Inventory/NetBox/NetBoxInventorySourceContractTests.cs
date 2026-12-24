// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The inventory source contract of <c>NetTiller.Testing</c> over the recorded pages.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetBoxInventorySourceContractTests
{
	/// <summary>Gets the scenarios of the contract.</summary>
	public static TheoryData<string> Scenarios => [.. DeviceInventorySourceContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OfTheNetBoxSource_Passes(string scenario)
	{
		await using NetBoxHarness harness = new();

		await DeviceInventorySourceContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	private sealed class NetBoxHarness : IDeviceInventorySourceContractHarness
	{
		private readonly List<IDisposable> _owned = [];

		public NetBoxHarness() => Source = Create(cannotList: false);

		public DeviceInventorySourceContractCapabilities Capabilities { get; } = new() { CanFail = true };

		public IDeviceInventorySource Source { get; }

		public IReadOnlyList<DeviceInventoryEntry> Entries { get; } = NetBoxTestData.ListedEntries();

		public IReadOnlyList<string> Sensitive { get; } = ["edge-router", "access-switch", "192.0.2", "netbox.example.net", "secret-token"];

		public ValueTask<IDeviceInventorySource> CreateSourceThatCannotListAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<IDeviceInventorySource>(Create(cannotList: true));

		public ValueTask DisposeAsync()
		{
			foreach (IDisposable owned in _owned)
			{
				owned.Dispose();
			}

			return ValueTask.CompletedTask;
		}

		private NetBoxInventorySource Create(bool cannotList)
		{
			StubNetBoxServer server = new();
			_owned.Add(server);
			if (cannotList)
			{
				server.Devices = static _ => StubNetBoxServer.Json("{}", HttpStatusCode.InternalServerError);
			}

			NetBoxInventorySource source = new(NetBoxTestData.Options(), server);
			_owned.Add(source);
			return source;
		}
	}
}
