// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// The session write gate contract suite of NetTiller.TestKit, run against the write gate that the lists register, in real sessions over a scripted Cisco IOS device: a package outside the core passes the same suite as the core. The gate has no dependency that could
/// fail and no time bound, so the scenarios about those are not applicable and are skipped with the reason.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class DenyListsWriteGateContractTests : SessionWriteGateContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ISessionWriteGateContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ISessionWriteGateContractHarness>(new ListsGateHarness());

	private sealed class ListsGateHarness : ISessionWriteGateContractHarness
	{
		private readonly ServiceProvider _provider = Build();

		public SessionWriteGateContractCapabilities Capabilities { get; } = new() { DecidesPerWrite = true, CanFail = false };

		public ISessionWriteGate Gate => _provider.GetServices<ISessionWriteGate>().OfType<DangerousCommandWriteGate>().Single();

		public IReadOnlyList<GatedWrite> Allowed { get; } =
		[
			new() { Kind = WriteKind.Command, Text = "show clock" },
			new() { Kind = WriteKind.ConfigLine, Text = "hostname lab1" },
			new() { Kind = WriteKind.ConfigLine, Text = "description uplink" },
			new() { Kind = WriteKind.Raw, Text = "show version\n" },
			new() { Kind = WriteKind.ConfigModeCommand, Text = "configure terminal" },
			new() { Kind = WriteKind.Save, Text = string.Empty },
		];

		public IReadOnlyList<GatedWrite> Denied { get; } =
		[
			new() { Kind = WriteKind.Command, Text = "write erase" },
			new() { Kind = WriteKind.ConfigLine, Text = "erase nvram:" },
			new() { Kind = WriteKind.Raw, Text = "show clock\nerase startup-config\n" },
			new() { Kind = WriteKind.ConfigModeCommand, Text = "format" },
		];

		public ValueTask<ISessionWriteGate> CreateGateWithFailingDependencyAsync(CancellationToken cancellationToken) =>
			throw new NotSupportedException("The gate of the lists has no dependency that could fail; the harness says so with CanFail.");

		public ValueTask<ISessionWriteGate> CreateGateWithHangingDependencyAsync(CancellationToken cancellationToken) =>
			throw new NotSupportedException("The gate of the lists has no dependency that could hang; the harness says so by setting no CallBound.");

		public async ValueTask DisposeAsync() => await _provider.DisposeAsync();

		private static ServiceProvider Build()
		{
			ServiceCollection services = new();
			_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddDefaultDrivers().AddDangerousCommandLists());
			return services.BuildServiceProvider();
		}
	}
}
