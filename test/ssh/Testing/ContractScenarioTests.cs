// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Testing.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Testing;

/// <summary>The contract scenario sets, against every built-in and against faulty implementations.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContractScenarioTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-KIT-017")]
	public async Task EveryBuiltInCipher_PassesEveryScenario()
	{
		await using ServiceProvider provider = Builtins();
		ISshRegistry registry = provider.GetRequiredService<ISshRegistry>();

		Assert.NotEmpty(registry.Ciphers.ToList());
		await PassAsync(registry.Ciphers, SshCipherContractScenarios.All);
	}

	[Fact]
	[Trait("Case", "TC-KIT-017")]
	public async Task EveryBuiltInMac_PassesEveryScenario()
	{
		await using ServiceProvider provider = Builtins();

		await PassAsync(provider.GetRequiredService<ISshRegistry>().Macs, SshMacContractScenarios.All);
	}

	[Fact]
	[Trait("Case", "TC-KIT-018")]
	public async Task EveryBuiltInKeyExchange_PassesEveryScenario()
	{
		await using ServiceProvider provider = Builtins();
		ISshRegistry registry = provider.GetRequiredService<ISshRegistry>();

		Assert.NotEmpty(registry.KeyExchanges.ToList());
		await PassAsync(registry.KeyExchanges, SshKeyExchangeContractScenarios.All);
	}

	[Theory]
	[InlineData(CipherFault.Nothing, "Encrypted_Packets_AreNotInClear")]
	[InlineData(CipherFault.AcceptsAnything, "ChangedPacket_IsRefused")]
	[InlineData(CipherFault.KeepsTheKey, "KeyAndIv_ZeroedAfterCreation_ChangeNothing")]
	[Trait("Case", "TC-KIT-017")]
	public async Task FaultyCipher_Fails(CipherFault fault, string scenario) =>
		await FailsAsync(SshCipherContractScenarios.All, new FaultyCipher(fault), scenario);

	[Fact]
	[Trait("Case", "TC-KIT-017")]
	public async Task FaultyMac_Fails() => await FailsAsync(SshMacContractScenarios.All, new FaultyMac(), "Changes_AreRefused");

	[Theory]
	[InlineData(KeyExchangeFault.DifferentSecrets, "BothSides_Agree")]
	[InlineData(KeyExchangeFault.SameSecretEveryRun, "Runs_DoNotRepeat")]
	[InlineData(KeyExchangeFault.HashLeavesOutTheMessages, "ChangedMessage_DoesNotPass")]
	[InlineData(KeyExchangeFault.UndeclaredMessage, "BothSides_Agree")]
	[InlineData(KeyExchangeFault.IgnoresCancellation, "Cancellation_EndsARun")]
	[Trait("Case", "TC-KIT-018")]
	public async Task FaultyKeyExchange_Fails(KeyExchangeFault fault, string scenario) =>
		await FailsAsync(SshKeyExchangeContractScenarios.All, new FaultyKeyExchange(fault), scenario);

	[Fact]
	[Trait("Case", "TC-KIT-019")]
	public async Task SyslogExporter_PassesEveryScenario()
	{
		foreach (SshContractScenario<ISshAuditSinkContractHarness> scenario in SshAuditSinkContractScenarios.All)
		{
			await using SyslogHarness harness = new();

			await scenario.RunAsync(harness, Token);
		}
	}

	[Theory]
	[InlineData(SinkFault.Loses, "Events_OneAfterTheOther_AreStoredOnceInOrder")]
	[InlineData(SinkFault.Repeats, "Events_WrittenAtOnce_AreAllStoredOnce")]
	[InlineData(SinkFault.SplitsLines, "PeerText_WithLineBreaks_StaysInOneRecord")]
	[InlineData(SinkFault.ThrowsWhenCancelled, "CancelledWrite_CancelsOrStores")]
	[Trait("Case", "TC-KIT-019")]
	public async Task FaultyAuditSink_Fails(SinkFault fault, string scenario)
	{
		await using FaultySink harness = new(fault);

		await FailsAsync<ISshAuditSinkContractHarness>(SshAuditSinkContractScenarios.All, harness, scenario);
	}

	[Fact]
	[Trait("Case", "TC-KIT-020")]
	public void TestingAssembly_ReferencesNoTestFramework() =>
		Assert.DoesNotContain(
			typeof(SshContractViolationException).Assembly.GetReferencedAssemblies(),
			static reference => reference.Name!.StartsWith("xunit", StringComparison.OrdinalIgnoreCase));

	private static ServiceProvider Builtins()
	{
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		builder.ConfigureAlgorithms(static algorithms =>
		{
			algorithms.AddLegacyAlgorithms("test");
			algorithms.AddPureMlKem("test");
		});

		return services.BuildServiceProvider();
	}

	private static async Task PassAsync<TSubject>(IEnumerable<TSubject> subjects, IReadOnlyList<SshContractScenario<TSubject>> scenarios)
		where TSubject : class, ISshAlgorithm
	{
		List<string> failures = [];

		foreach (TSubject subject in subjects)
		{
			foreach (SshContractScenario<TSubject> scenario in scenarios)
			{
				Exception? failure = await Record.ExceptionAsync(() => scenario.RunAsync(subject, Token));

				if (failure is not null)
				{
					failures.Add($"{subject.Name}: {failure.Message}");
				}
			}
		}

		Assert.Empty(failures);
	}

	private static async Task FailsAsync<TSubject>(IReadOnlyList<SshContractScenario<TSubject>> scenarios, TSubject subject, string name)
		where TSubject : class
	{
		SshContractScenario<TSubject> scenario = Assert.Single(scenarios, candidate => candidate.Name == name);

		SshContractViolationException violation = await Assert.ThrowsAsync<SshContractViolationException>(() => scenario.RunAsync(subject, Token));

		Assert.StartsWith($"{name}: ", violation.Message, StringComparison.Ordinal);
	}
}
