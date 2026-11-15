// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The contract suites of the single-call seams of NetTiller.TestKit, run against what the sample registers for each: the recording audit sink, the recording approval hook, the command policy that refuses a reload, the two
/// secret decoders (environment variables and files) and the inventory source of the loopback device. A package outside the product passes the same suites as the core. The sample has no credential provider and no state source, so
/// those two suites have no run here.
/// </summary>
/// <remarks>
/// <para>
/// A scenario that the harness cannot exercise is reported as skipped with the reason: the approval hook of the sample allows every operation and has no operation it refuses, so only the scenario that asks it about every kind of
/// operation applies; the environment decoder cannot be made to fail. The command policy and the inventory source are internal to the sample, so a harness gets them from the container the way a host does. The cells that are
/// skipped are pinned by a fixed list (<see cref="SkippedCells_AreExactlyTheCellsTheSampleCannotExercise"/>), so a new skipped cell, which would otherwise hide in a green run, fails a test.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SampleSeamContractTests
{
	/// <summary>Gets the scenarios of the audit sink suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> AuditSinkScenarios => [.. AuditSinkContractScenarios.All.Select(static scenario => scenario.Name)];

	/// <summary>Gets the scenarios of the approval hook suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> ApprovalHookScenarios => [.. ApprovalHookContractScenarios.All.Select(static scenario => scenario.Name)];

	/// <summary>Gets the scenarios of the command policy suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> CommandPolicyScenarios => [.. CommandPolicyContractScenarios.All.Select(static scenario => scenario.Name)];

	/// <summary>Gets the scenarios of the secret decoder suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> SecretDecoderScenarios => [.. SecretDecoderContractScenarios.All.Select(static scenario => scenario.Name)];

	/// <summary>Gets the scenarios of the inventory source suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> InventoryScenarios => [.. DeviceInventorySourceContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the audit sink of the sample keeps the audit sink contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(AuditSinkScenarios))]
	public async Task AuditSink_OfTheSample_KeepsTheContract(string scenario)
	{
		// Arrange
		await using AuditSinkHarness harness = new();

		// Act and Assert
		await RunAsync(AuditSinkContractScenarios.Find(scenario), harness);
	}

	/// <summary>
	/// Verifies that the approval hook of the sample keeps the approval hook contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(ApprovalHookScenarios))]
	public async Task ApprovalHook_OfTheSample_KeepsTheContract(string scenario)
	{
		// Arrange
		await using ApprovalHookHarness harness = new();

		// Act and Assert
		await RunAsync(ApprovalHookContractScenarios.Find(scenario), harness);
	}

	/// <summary>
	/// Verifies that the command policy of the sample, which the container hands out, keeps the command policy contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(CommandPolicyScenarios))]
	public async Task CommandPolicy_OfTheSample_KeepsTheContract(string scenario)
	{
		// Arrange
		await using CommandPolicyHarness harness = new();

		// Act and Assert
		await RunAsync(CommandPolicyContractScenarios.Find(scenario), harness);
	}

	/// <summary>
	/// Verifies that the decoder for environment variables keeps the secret decoder contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(SecretDecoderScenarios))]
	public async Task SecretDecoder_ForEnvironmentVariables_KeepsTheContract(string scenario)
	{
		// Arrange
		await using EnvironmentDecoderHarness harness = new();

		// Act and Assert
		await RunAsync(SecretDecoderContractScenarios.Find(scenario), harness);
	}

	/// <summary>
	/// Verifies that the decoder for files keeps the secret decoder contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(SecretDecoderScenarios))]
	public async Task SecretDecoder_ForFiles_KeepsTheContract(string scenario)
	{
		// Arrange
		await using FileDecoderHarness harness = new();

		// Act and Assert
		await RunAsync(SecretDecoderContractScenarios.Find(scenario), harness);
	}

	/// <summary>
	/// Verifies that the inventory source of the sample, which the registry hands out, keeps the inventory source contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(InventoryScenarios))]
	public async Task Inventory_OfTheSample_KeepsTheContract(string scenario)
	{
		// Arrange
		await using InventoryHarness harness = new();

		// Act and Assert
		await RunAsync(DeviceInventorySourceContractScenarios.Find(scenario), harness);
	}

	/// <summary>
	/// Verifies, by a fixed list, the cells (a suite and a scenario) that are reported as not applicable to the sample and therefore skipped by the tests above: the approval hook of the sample allows every operation and has none
	/// to refuse, so five of its six scenarios need a refusal and do not apply; the decoder for environment variables and the inventory source of the loopback device cannot be made to fail. A new skipped cell changes the list.
	/// </summary>
	/// <returns>A task that completes when every cell has been run.</returns>
	[Fact]
	public async Task SkippedCells_AreExactlyTheCellsTheSampleCannotExercise()
	{
		// Arrange
		List<string> skipped = [];

		// Act
		foreach (ContractScenario<IAuditSinkContractHarness> scenario in AuditSinkContractScenarios.All)
		{
			await using AuditSinkHarness harness = new();
			await NoteIfNotApplicableAsync(skipped, "audit sink", scenario, harness);
		}

		foreach (ContractScenario<IApprovalHookContractHarness> scenario in ApprovalHookContractScenarios.All)
		{
			await using ApprovalHookHarness harness = new();
			await NoteIfNotApplicableAsync(skipped, "approval hook", scenario, harness);
		}

		foreach (ContractScenario<ICommandPolicyContractHarness> scenario in CommandPolicyContractScenarios.All)
		{
			await using CommandPolicyHarness harness = new();
			await NoteIfNotApplicableAsync(skipped, "command policy", scenario, harness);
		}

		foreach (ContractScenario<ISecretDecoderContractHarness> scenario in SecretDecoderContractScenarios.All)
		{
			await using EnvironmentDecoderHarness harness = new();
			await NoteIfNotApplicableAsync(skipped, "environment decoder", scenario, harness);
		}

		foreach (ContractScenario<ISecretDecoderContractHarness> scenario in SecretDecoderContractScenarios.All)
		{
			await using FileDecoderHarness harness = new();
			await NoteIfNotApplicableAsync(skipped, "file decoder", scenario, harness);
		}

		foreach (ContractScenario<IDeviceInventorySourceContractHarness> scenario in DeviceInventorySourceContractScenarios.All)
		{
			await using InventoryHarness harness = new();
			await NoteIfNotApplicableAsync(skipped, "inventory source", scenario, harness);
		}

		// Assert
		Assert.Equal(
			[
				"approval hook: RequestAsync_ForAllowedAndRefusedOperations_DecidesAsTheHarnessSays",
				"approval hook: RequestAsync_AfterARefusal_DecidesAsBefore",
				"approval hook: RequestAsync_Concurrently_DecidesEachRequestOnItsOwn",
				"approval hook: RequestAsync_WhenItRefuses_GivesAReasonCodeThatQuotesNoValueOfTheCall",
				"approval hook: RequestAsync_WithACancelledToken_NeverAllowsARefusedOperation",
				"environment decoder: DecodeAsync_WhenTheInfrastructureFails_NamesNeitherTheReferenceNorTheValue",
				"inventory source: ListAsync_WhenTheSourceCannotList_FailsFromTheEnumerationBeforeTheFirstEntry",
			],
			skipped);
	}

	private static async Task NoteIfNotApplicableAsync<THarness>(List<string> skipped, string suite, ContractScenario<THarness> scenario, THarness harness)
	{
		try
		{
			await scenario.RunAsync(harness, Ct);
		}
		catch (ContractNotApplicableException)
		{
			skipped.Add($"{suite}: {scenario.Name}");
		}
	}

	private static async Task RunAsync<THarness>(ContractScenario<THarness> scenario, THarness harness)
	{
		try
		{
			await scenario.RunAsync(harness, Ct);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}

	private sealed class AuditSinkHarness : IAuditSinkContractHarness
	{
		private readonly RecordingAuditSink _sink = new();

		public AuditSinkContractCapabilities Capabilities { get; } = new();

		public IAuditSink Sink => _sink;

		public ValueTask<IReadOnlyList<AuditEvent>> ReadStoredAsync(CancellationToken cancellationToken) => ValueTask.FromResult(_sink.Events);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class ApprovalHookHarness : IApprovalHookContractHarness
	{
		public ApprovalHookContractCapabilities Capabilities { get; } = new();

		public IApprovalHook Hook { get; } = new RecordingApprovalHook();

		public IReadOnlyList<DeviceOperationContext> Allowed { get; } = [new(DeviceOperationKind.SendCommand, "allowed-host.example.net", 22, "linux", "allowed-device", "allowed-key", "allowed-domain", "ssh", 1, new OperationActor("allowed-actor"))];

		// The hook of the sample allows every operation, so there is nothing for it to refuse.
		public IReadOnlyList<DeviceOperationContext> Denied { get; } = [];

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class CommandPolicyHarness : ICommandPolicyContractHarness
	{
		private readonly ServiceProvider _provider = SampleHost.Build(new SampleParts());

		public CommandPolicyContractCapabilities Capabilities { get; } = new();

		public ICommandPolicy Policy => _provider.GetServices<ICommandPolicy>().Single();

		public IReadOnlyList<string> Allowed { get; } = ["show clock", "show version"];

		public IReadOnlyList<string> Denied { get; } = ["reload", "reload in 5"];

		public async ValueTask DisposeAsync() => await _provider.DisposeAsync();
	}

	private sealed class EnvironmentDecoderHarness : ISecretDecoderContractHarness
	{
		private static readonly Dictionary<string, string> _variables = new(StringComparer.Ordinal)
		{
			["NETTILLER_ALPHA_0001"] = "value-of-alpha-0001",
			["NETTILLER_BETA_0002"] = "  value-of-beta-0002  ",
		};

		public SecretDecoderContractCapabilities Capabilities { get; } = new();

		public ISecretDecoder Decoder { get; } = new EnvironmentSecretDecoder(EnvironmentSecretDecoder.DEFAULT_PREFIX, name => _variables.GetValueOrDefault(name));

		public IReadOnlyList<KnownSecret> Known { get; } = [new("NETTILLER_ALPHA_0001", "value-of-alpha-0001"), new("NETTILLER_BETA_0002", "  value-of-beta-0002  ")];

		public IReadOnlyList<string> Unknown { get; } = ["NETTILLER_MISSING_9999", "OTHER_PREFIX_ALPHA_0001"];

		public ValueTask<ISecretDecoder> CreateDecoderWithFailingInfrastructureAsync(CancellationToken cancellationToken) =>
			throw new NotSupportedException("The decoder reads a table and cannot fail; the harness says so with CanFail.");

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class FileDecoderHarness : ISecretDecoderContractHarness
	{
		private readonly DirectoryInfo _secrets = Directory.CreateTempSubdirectory("sample-secrets-");

		private readonly DirectoryInfo _broken = Directory.CreateTempSubdirectory("sample-broken-secrets-");

		public FileDecoderHarness()
		{
			File.WriteAllText(Path.Combine(_secrets.FullName, "alpha-0001.secret"), "value-of-alpha-0001\n");
			File.WriteAllText(Path.Combine(_secrets.FullName, "beta-0002.secret"), "  value-of-beta-0002  ");

			// A directory that is named like the reference is a file that cannot be read.
			_ = Directory.CreateDirectory(Path.Combine(_broken.FullName, "alpha-0001.secret"));
			_ = Directory.CreateDirectory(Path.Combine(_broken.FullName, "beta-0002.secret"));
			Decoder = new FileSecretDecoder(_secrets.FullName);
		}

		public SecretDecoderContractCapabilities Capabilities { get; } = new() { CanFail = true };

		public ISecretDecoder Decoder { get; }

		public IReadOnlyList<KnownSecret> Known { get; } = [new("alpha-0001.secret", "value-of-alpha-0001"), new("beta-0002.secret", "  value-of-beta-0002  ")];

		public IReadOnlyList<string> Unknown { get; } = ["missing-9999.secret", "../alpha-0001.secret"];

		public ValueTask<ISecretDecoder> CreateDecoderWithFailingInfrastructureAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<ISecretDecoder>(new FileSecretDecoder(_broken.FullName));

		public ValueTask DisposeAsync()
		{
			_secrets.Delete(recursive: true);
			_broken.Delete(recursive: true);
			return ValueTask.CompletedTask;
		}
	}

	private sealed class InventoryHarness : IDeviceInventorySourceContractHarness
	{
		private readonly ServiceProvider _provider = SampleHost.Build(new SampleParts());

		public DeviceInventorySourceContractCapabilities Capabilities { get; } = new();

		public IDeviceInventorySource Source => _provider.GetRequiredService<InventorySourceRegistry>().All.Single();

		public IReadOnlyList<DeviceInventoryEntry> Entries { get; } = [new() { Name = "loopback-1", Host = SampleHost.HOST, Port = SampleHost.PORT, DeviceType = SampleNames.DEVICE_TYPE }];

		public IReadOnlyList<string> Sensitive { get; } = [];

		public ValueTask<IDeviceInventorySource> CreateSourceThatCannotListAsync(CancellationToken cancellationToken) =>
			throw new NotSupportedException("The loopback device is in memory and cannot fail to list; the harness says so with CanFail.");

		public async ValueTask DisposeAsync() => await _provider.DisposeAsync();
	}
}
