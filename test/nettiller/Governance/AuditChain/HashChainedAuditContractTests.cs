// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// The audit sink contract suite of NetTiller.TestKit, run against the sink of the hash-chained audit: the events of every outcome come back from the chain with every member they were written with, events written from several threads are all there once and whole,
/// and a write with a token that is already canceled throws the cancellation or is stored. The store is read back from the chain, line by line, so the suite also proves that a record holds everything an event holds.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HashChainedAuditContractTests
{
	/// <summary>Gets the names of the scenarios of the audit sink suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios => [.. AuditSinkContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the sink keeps the audit sink contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Sink_KeepsTheAuditSinkContract(string scenario)
	{
		// Arrange
		await using ChainHarness harness = new();

		// Act and Assert
		try
		{
			await AuditSinkContractScenarios.Find(scenario).RunAsync(harness, Ct);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}

	private sealed class ChainHarness : IAuditSinkContractHarness
	{
		private readonly ScriptedStream _destination = new();

		public ChainHarness() => Sink = new HashChainedAuditSink(() => _destination, AuditChainHead.Genesis, maxPendingRecords: 1024);

		// The sink drops an event only when its pending records are at the limit (1024), which the few events of the scenarios never reach, so it is held to the default: every event is kept, once, in order.
		public AuditSinkContractCapabilities Capabilities { get; } = new();

		public IAuditSink Sink { get; }

		public ValueTask<IReadOnlyList<AuditEvent>> ReadStoredAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<IReadOnlyList<AuditEvent>>([.. ChainFixtures.Lines(_destination).Select(Read)]);

		public async ValueTask DisposeAsync()
		{
			await ((HashChainedAuditSink)Sink).DisposeAsync();
			await _destination.DisposeAsync();
		}

		private static string? Optional(JsonElement root, string name) => root.TryGetProperty(name, out JsonElement value) ? value.GetString() : null;

		private static AuditEvent Read(string line)
		{
			using JsonDocument document = JsonDocument.Parse(line);
			JsonElement root = document.RootElement;
			return new AuditEvent
			{
				Timestamp = DateTimeOffset.ParseExact(root.GetProperty("timestamp").GetString()!, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
				Kind = Enum.Parse<DeviceOperationKind>(root.GetProperty("kind").GetString()!),
				Host = root.GetProperty("host").GetString()!,
				Port = root.GetProperty("port").GetInt32(),
				DeviceType = root.GetProperty("deviceType").GetString()!,
				Identity = root.GetProperty("identity").GetString()!,
				CredentialDomain = root.GetProperty("credentialDomain").GetString(),
				TransportName = root.GetProperty("transport").GetString(),
				CommandCount = root.GetProperty("commandCount").GetInt32(),
				IsDryRun = root.GetProperty("isDryRun").GetBoolean(),
				Outcome = Enum.Parse<AuditOutcome>(root.GetProperty("outcome").GetString()!),
				FailureKind = root.GetProperty("failureKind").GetString() is { } failure ? Enum.Parse<NetTillerFailureKind>(failure) : null,
				Sequence = root.GetProperty("sequence").GetInt64(),
				Actor = root.GetProperty("actor").GetString(),
				ReasonCode = root.GetProperty("reasonCode").GetString(),
				Duration = TimeSpan.FromTicks(root.GetProperty("durationTicks").GetInt64()),

				// Only a record of a typed operation has these members.
				Protocol = Optional(root, "protocol"),
				OperationName = Optional(root, "operationName"),
				Access = Optional(root, "access") is { } access ? Enum.Parse<DeviceOperationAccess>(access) : null,
			};
		}
	}
}
