// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental endpoint contract

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Runs the endpoint contract scenarios against the runner that <c>AddNetTiller</c> registers, over the in-memory device.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The base class disposes the harness of each scenario.")]
public sealed class RunnerEndpointContractTests : EndpointContractTests
{
	/// <inheritdoc/>
	protected override ValueTask<IEndpointContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IEndpointContractHarness>(new Harness());

	/// <summary>
	/// Verifies that a harness whose host records nothing skips the transcript scenarios and still has its other sinks checked for secrets.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Scenarios_OnAHostThatRecordsNothing_SkipTheTranscript()
	{
		// Arrange, act and assert
		await using (Harness harness = new(records: false))
		{
			await EndpointContractScenarios.Find("Secrets_NeverAppearInAnySink").RunAsync(harness, TestContext.Current.CancellationToken);
		}

		foreach (string name in (string[])["Transcript_RecordsRpcKindSchema2_WithCorrelation_AndRedactedBodies", "Transcript_WithoutRedaction_RecordsEnvelopeOnly"])
		{
			await using Harness harness = new(records: false);
			ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(
				() => EndpointContractScenarios.Find(name).RunAsync(harness, TestContext.Current.CancellationToken));
			Assert.Contains("records no transcript", skipped.Message, StringComparison.Ordinal);
		}
	}

	private sealed class Harness : IEndpointContractHarness
	{
		private readonly OperationRunnerRig _rig = new();

		public Harness(bool records = true)
		{
			void Transcripts(IServiceCollection collection)
			{
				if (records)
				{
					_ = collection.AddSingleton(_rig.Sinks.Transcripts);
				}
			}

			Capabilities = new EndpointContractCapabilities { RecordsTranscripts = records };
			ServiceProvider services = _rig.Build(Transcripts);
			Runner = services.GetRequiredService<IDeviceOperationRunner>();
			Health = services.GetRequiredService<NetTillerHealth>();
			FailClosedRunner = _rig.Build(Transcripts, static options => options.AuditFailureMode = AuditFailureMode.FailClosed).GetRequiredService<IDeviceOperationRunner>();
			RunnerWithoutApprovalHook = _rig.Build(Transcripts, approvalHook: false).GetRequiredService<IDeviceOperationRunner>();
			RunnerWithRedactedOutput = _rig.Build(Transcripts, static options => options.RedactCommandOutput = true).GetRequiredService<IDeviceOperationRunner>();
		}

		public EndpointContractCapabilities Capabilities { get; }

		public IDeviceOperationRunner Runner { get; }

		public IDeviceOperationRunner FailClosedRunner { get; }

		public IDeviceOperationRunner RunnerWithoutApprovalHook { get; }

		public IDeviceOperationRunner RunnerWithRedactedOutput { get; }

		public RecordingSinks Sinks => _rig.Sinks;

		public LoopbackDeviceBase Device => _rig.Device;

		public NetTillerHealth Health { get; }

		public DeviceCredentials OtherCredentials { get; } = new() { Token = "other-token-fake" };

		public DeviceOperationSpec ReadSpec => OperationRunnerRig.Read;

		public DeviceOperationSpec WriteSpec => OperationRunnerRig.Write;

		public DeviceOperationSpec ControlSpec => OperationRunnerRig.Control;

		public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> ReadWork => OperationRunnerRig.ReadWork;

		public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> WriteWork => OperationRunnerRig.WriteWork;

		public DeviceEndpointRequest NewRequest(string host) => _rig.NewRequest(host);

		public ValueTask LoseLeasesAsync() => _rig.Leases.LoseAllAsync();

		public void FailLeaseStore() => _rig.Leases.StoreFails = true;

		public ValueTask DisposeAsync() => _rig.DisposeAsync();
	}
}
