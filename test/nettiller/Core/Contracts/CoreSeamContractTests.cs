// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;
using GoldBull.NetTiller.Core.Governance;
using GoldBull.NetTiller.Core.Parsing;
using GoldBull.NetTiller.Core.State;
using GoldBull.NetTiller.TestKit.Contracts;
using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// The contract suites of the single-call seams, run against what NetTiller.Core has for each: the reference command policy (as a deny list and as an allow list), the inventory sources of a file and of the configuration, and
/// the recording sink, hook and decoder that the tests of the plugin API use where the core ships no implementation of its own. NetTiller.Core ships no credential provider and no state source, so those two suites run on
/// the reference doubles of their own suite tests.
/// </summary>
/// <remarks>The tests of the suites themselves, with the doubles that break one clause each, are in the classes named after the suite; this class runs the clauses on the real thing.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CoreSeamContractTests
{
	private const string REFUSED_IDENTITY = "refused-device";

	private static readonly DeviceInventoryEntry[] _fleet =
	[
		new() { Name = "dc-core-1", Host = "10.20.0.1", Port = 22, DeviceType = "cisco_ios" },
		new() { Name = "dc-core-2", Host = "10.20.0.2" },
		new() { Name = "dc-edge-3", Host = "10.20.0.3", Port = 830, DeviceType = "junos" },
	];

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

	/// <summary>Gets the scenarios of the template source suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> TemplateSourceScenarios => [.. TemplateSourceContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the recording audit sink of the plugin API tests keeps the audit sink contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(AuditSinkScenarios))]
	public async Task AuditSink_RecordingSink_KeepsTheContract(string scenario)
	{
		// Arrange
		await using AuditSinkHarness harness = new();

		// Act and Assert
		await AuditSinkContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	/// <summary>
	/// Verifies that the recording approval hook of the plugin API tests keeps the approval hook contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(ApprovalHookScenarios))]
	public async Task ApprovalHook_RecordingHook_KeepsTheContract(string scenario)
	{
		// Arrange
		await using ApprovalHookHarness harness = new();

		// Act and Assert
		await ApprovalHookContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	/// <summary>
	/// Verifies that the reference command policy, built as a deny list and as an allow list, keeps the command policy contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(CommandPolicyScenarios))]
	public async Task CommandPolicy_ReferencePolicy_KeepsTheContract(string scenario)
	{
		// Arrange
		await using CommandPolicyHarness denyList = new(options =>
		{
			options.DenyPatterns.Add("^write erase$");
			options.DenyPatterns.Add(@"^delete\b");
		});
		await using CommandPolicyHarness allowList = new(options => options.AllowPatterns.Add(@"^show\b"));

		// Act and Assert
		await CommandPolicyContractScenarios.Find(scenario).RunAsync(denyList, Ct);
		await CommandPolicyContractScenarios.Find(scenario).RunAsync(allowList, Ct);
	}

	/// <summary>
	/// Verifies that the recording secret decoder of the plugin API tests keeps the secret decoder contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(SecretDecoderScenarios))]
	public async Task SecretDecoder_RecordingDecoder_KeepsTheContract(string scenario)
	{
		// Arrange
		await using SecretDecoderHarness harness = new();

		// Act and Assert
		await SecretDecoderContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	/// <summary>
	/// Verifies that the inventory source of a JSON file keeps the inventory source contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(InventoryScenarios))]
	public async Task Inventory_FileSource_KeepsTheContract(string scenario)
	{
		// Arrange
		await using FileInventoryHarness harness = new();

		// Act and Assert
		await DeviceInventorySourceContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	/// <summary>
	/// Verifies that the inventory source of the configuration keeps the inventory source contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(InventoryScenarios))]
	public async Task Inventory_ConfigurationSource_KeepsTheContract(string scenario)
	{
		// Arrange
		await using ConfigurationInventoryHarness harness = new();

		// Act and Assert
		await DeviceInventorySourceContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	/// <summary>
	/// Verifies that the template source of the core that holds its resources in memory keeps the template source contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(TemplateSourceScenarios))]
	public async Task TemplateSource_InMemorySource_KeepsTheContract(string scenario)
	{
		// Arrange
		await using TemplateSourceHarness harness = new();

		// Act and Assert
		await TemplateSourceContractScenarios.Find(scenario).RunAsync(harness, Ct);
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
		private readonly RecordingApprovalHook _hook = new()
		{
			Handler = static (context, _) => ValueTask.FromResult(context.Identity == REFUSED_IDENTITY ? ApprovalDecision.Deny() : ApprovalDecision.Allow()),
		};

		public ApprovalHookContractCapabilities Capabilities { get; } = new();

		public IApprovalHook Hook => _hook;

		public IReadOnlyList<DeviceOperationContext> Allowed { get; } = [new(DeviceOperationKind.SendCommand, "allowed-host.example.net", 22, "linux", "allowed-device", "allowed-key", "allowed-domain", "ssh", 1, new OperationActor("allowed-actor"))];

		public IReadOnlyList<DeviceOperationContext> Denied { get; } = [new(DeviceOperationKind.SendCommand, "refused-host.example.net", 22, "linux", REFUSED_IDENTITY, "refused-key", "refused-domain", "ssh", 1, new OperationActor("refused-actor"))];

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class CommandPolicyHarness(Action<CommandPolicyOptions> configure) : ICommandPolicyContractHarness
	{
		public CommandPolicyContractCapabilities Capabilities { get; } = new();

		public ICommandPolicy Policy { get; } = Build(configure);

		public IReadOnlyList<string> Allowed { get; } = ["show clock", "show version"];

		public IReadOnlyList<string> Denied { get; } = ["write erase", "delete flash:old.cfg"];

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		private static CommandPolicy Build(Action<CommandPolicyOptions> configure)
		{
			CommandPolicyOptions options = new();
			configure(options);
			return CommandPolicy.Create(options, nameof(configure));
		}
	}

	private sealed class SecretDecoderHarness : ISecretDecoderContractHarness
	{
		private static readonly Dictionary<string, string> _table = new(StringComparer.Ordinal)
		{
			["ref-alpha-0001"] = "value-of-alpha-0001",
			["ref-beta-0002"] = "  value-of-beta-0002  ",
		};

		public SecretDecoderContractCapabilities Capabilities { get; } = new() { CanFail = true };

		public ISecretDecoder Decoder { get; } = RecordingSecretDecoder.Table("recording", _table);

		public IReadOnlyList<KnownSecret> Known { get; } = [new("ref-alpha-0001", "value-of-alpha-0001"), new("ref-beta-0002", "  value-of-beta-0002  ")];

		public IReadOnlyList<string> Unknown { get; } = ["ref-missing-9999"];

		public ValueTask<ISecretDecoder> CreateDecoderWithFailingInfrastructureAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<ISecretDecoder>(RecordingSecretDecoder.Failing("recording", new IOException("the vault cannot be reached")));

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class FileInventoryHarness : IDeviceInventorySourceContractHarness
	{
		private readonly TempDirectory _temp = new();

		public FileInventoryHarness()
		{
			string root = _temp.Combine("inventory");
			_ = Directory.CreateDirectory(root);
			File.WriteAllText(
				Path.Combine(root, "fleet.json"),
				"""
				[
				{ "name": "dc-core-1", "host": "10.20.0.1", "port": 22, "deviceType": "cisco_ios" },
				{ "name": "dc-core-2", "host": "10.20.0.2" },
				{ "name": "dc-edge-3", "host": "10.20.0.3", "port": 830, "deviceType": "junos" }
				]
				""");
			Source = new FileDeviceInventorySource(new DeviceInventoryFileOptions { Root = root, Path = "fleet.json" });
		}

		public DeviceInventorySourceContractCapabilities Capabilities { get; } = new() { CanFail = true };

		public IDeviceInventorySource Source { get; }

		public IReadOnlyList<DeviceInventoryEntry> Entries => _fleet;

		public IReadOnlyList<string> Sensitive { get; } = ["dc-core", "dc-edge", "10.20.0", "fleet.json", "missing.json"];

		public ValueTask<IDeviceInventorySource> CreateSourceThatCannotListAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<IDeviceInventorySource>(new FileDeviceInventorySource(new DeviceInventoryFileOptions { Root = _temp.Combine("inventory"), Path = "missing.json" }));

		public ValueTask DisposeAsync()
		{
			_temp.Dispose();
			return ValueTask.CompletedTask;
		}
	}

	private sealed class ConfigurationInventoryHarness : IDeviceInventorySourceContractHarness
	{
		public ConfigurationInventoryHarness()
		{
			Source = new ConfigurationDeviceInventorySource(Configure(broken: false), new DeviceInventoryConfigurationOptions());
		}

		public DeviceInventorySourceContractCapabilities Capabilities { get; } = new() { CanFail = true };

		public IDeviceInventorySource Source { get; }

		public IReadOnlyList<DeviceInventoryEntry> Entries => _fleet;

		public IReadOnlyList<string> Sensitive { get; } = ["dc-core", "dc-edge", "10.20.0", "NetTiller:Inventory"];

		public ValueTask<IDeviceInventorySource> CreateSourceThatCannotListAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<IDeviceInventorySource>(new ConfigurationDeviceInventorySource(Configure(broken: true), new DeviceInventoryConfigurationOptions()));

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		// A member that has members of its own is not a text, so the inventory does not have the documented shape.
		private static IConfiguration Configure(bool broken)
		{
			Dictionary<string, string?> values = new(StringComparer.Ordinal)
			{
				["NetTiller:Inventory:0:Name"] = "dc-core-1",
				["NetTiller:Inventory:0:Host"] = "10.20.0.1",
				["NetTiller:Inventory:0:Port"] = "22",
				["NetTiller:Inventory:0:DeviceType"] = "cisco_ios",
				["NetTiller:Inventory:1:Name"] = "dc-core-2",
				["NetTiller:Inventory:1:Host"] = "10.20.0.2",
				["NetTiller:Inventory:2:Name"] = "dc-edge-3",
				["NetTiller:Inventory:2:Host"] = "10.20.0.3",
				["NetTiller:Inventory:2:Port"] = "830",
				["NetTiller:Inventory:2:DeviceType"] = "junos",
			};
			if (broken)
			{
				values["NetTiller:Inventory:1:Name:Deep"] = "x";
			}

			return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		}
	}

	private sealed class TemplateSourceHarness : ITemplateSourceContractHarness
	{
		private static readonly KeyValuePair<string, byte[]>[] _resources =
		[
			new("show-version.template", System.Text.Encoding.UTF8.GetBytes("Value VERSION (\\S+)\n\nStart\n  ^Version ${VERSION} -> Record\n")),
			new("show-interfaces.template", System.Text.Encoding.UTF8.GetBytes("Value NAME (\\S+)\n\nStart\n  ^${NAME} is up -> Record\n")),
			new("show-clock.template", System.Text.Encoding.UTF8.GetBytes("Start\n  ^Clock -> Record\n")),
		];

		public TemplateSourceContractCapabilities Capabilities { get; } = new() { CanBeEmpty = true };

		public ITemplateSource Source { get; } = new InMemoryTemplateSource(_resources);

		public IReadOnlyDictionary<string, byte[]> Contents { get; } = _resources.ToDictionary(static resource => resource.Key, static resource => resource.Value, StringComparer.Ordinal);

		public ValueTask<ITemplateSource> CreateEmptySourceAsync(CancellationToken cancellationToken) => ValueTask.FromResult<ITemplateSource>(new InMemoryTemplateSource([]));

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
