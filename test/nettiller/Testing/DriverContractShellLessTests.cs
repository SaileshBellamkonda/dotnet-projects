// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the shell-less platform belongs to the experimental endpoint model

using GoldBull.NetTiller.Testing.Contracts;
using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Drivers;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The driver contract on a platform without a shell (<see cref="PlatformDescriptor.HasNoShell"/>), which a package registers for a device that is reached through an endpoint only.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverContractShellLessTests : DriverContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter disposes the harness after each scenario.")]
	protected override ValueTask<IDriverContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IDriverContractHarness>(new Harness());

	private sealed class Harness : IDriverContractHarness
	{
		private static readonly PlatformDescriptor _platform = new() { Name = "acme_pdu", HasNoShell = true, AcceptedLogins = [] };

		public DriverContractCapabilities Capabilities { get; } = new() { HasTemplates = false, HasFileTransfer = false };

		public PlatformDescriptor Descriptor => _platform;

		public DeviceDriverRegistry Registry { get; } = TestRegistries.Build(static drivers => drivers.AddDriver(_platform, static () => new PduDriver(_platform)));

		public IReadOnlyList<DriverPromptSample> PromptSamples { get; } = [];

		public IReadOnlyCollection<string>? TemplatePlatforms { get; } = [];

		public IReadOnlyList<DriverSetupSample> SetupSamples { get; } = [];

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class PduDriver(PlatformDescriptor platform) : DeviceDriver(platform);
}
