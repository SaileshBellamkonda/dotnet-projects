// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// The inventory source contract of <c>NetTiller.Testing</c> over the recorded pages.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NautobotInventorySourceContractTests
{
	/// <summary>Gets the scenarios of the contract.</summary>
	public static TheoryData<string> Scenarios => [.. DeviceInventorySourceContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OfTheNautobotSource_Passes(string scenario)
	{
		await using NautobotHarness harness = new();

		await DeviceInventorySourceContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	private sealed class NautobotHarness : IDeviceInventorySourceContractHarness
	{
		private readonly List<IDisposable> _owned = [];

		public NautobotHarness() => Source = Create(cannotList: false);

		public DeviceInventorySourceContractCapabilities Capabilities { get; } = new() { CanFail = true };

		public IDeviceInventorySource Source { get; }

		public IReadOnlyList<DeviceInventoryEntry> Entries { get; } = NautobotTestData.ListedEntries();

		public IReadOnlyList<string> Sensitive { get; } = ["edge-router", "access-switch", "192.0.2", "nautobot.example.net", "secret-token"];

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

		private NautobotInventorySource Create(bool cannotList)
		{
			StubNautobotServer server = new();
			_owned.Add(server);
			if (cannotList)
			{
				server.Devices = static _ => StubNautobotServer.Json("{}", HttpStatusCode.InternalServerError);
			}

			NautobotInventorySource source = new(NautobotTestData.Options(), server);
			_owned.Add(source);
			return source;
		}
	}
}
