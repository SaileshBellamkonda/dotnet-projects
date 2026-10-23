// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the credential provider contract suite itself: a provider that keeps the contract passes every scenario, and the same provider made to break one clause fails the scenario of that clause, with a message that
/// starts with the name of the scenario. Every scenario has at least one such failing example. The provider that keeps the contract is the reference double of these tests, because NetTiller.Core ships no provider and the sample
/// has none.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceCredentialProviderContractSuiteTests
{
	private const string KNOWN = "GetCredentialsAsync_ForAKnownDevice_ReturnsItsCredentials";

	private const string UNKNOWN = "GetCredentialsAsync_ForAnUnknownDevice_AnswersNullToFallBack";

	private const string CONCURRENT = "GetCredentialsAsync_ForSeveralDevicesAtOnce_AnswersEachItsOwn";

	private const string CANCELLED = "GetCredentialsAsync_WithACancelledToken_CancelsOrAnswersCorrectly";

	private const string FIRST_HOST = "known-host-1.example.net";

	private const string UNKNOWN_HOST = "unknown-host.example.net";

	private enum Fault
	{
		None,
		AnswersNullForAKnownDevice,
		AnswersTheCredentialsOfAnotherDevice,
		LosesThePassword,
		AnswersNullOnTheSecondCall,
		AnswersCredentialsForAnUnknownDevice,
		ThrowsForAnUnknownDevice,
		AnswersNullToKnownDevicesInFlightTogether,
		AnswersTheWrongDeviceOnACancelledToken,
		ThrowsOnACancelledToken,
		AnswersCredentialsForAnUnknownDeviceOnACancelledToken,
		CancelsOnACancelledToken,
		AnswersNullOnACancelledToken,
		LosesThePrivilegedModeSecret,
		LosesThePrivateKey,
		LosesThePassphrase,
		AnswersAnotherDevicesPassword,
		AnswersAnotherDevicesPrivilegedModeSecret,
		AnswersAnotherDevicesPrivateKey,
		AnswersAnotherDevicesPassphrase,
	}

	// A provider broken in one place: the scenario that must fail, the name of the case, and what the message must say.
	private static readonly (string Scenario, Fault Fault, string Message)[] _failures =
	[
		(KNOWN, Fault.AnswersNullForAKnownDevice, "The provider answered null for the device 'known-host-1.example.net' on call number 1, which the harness lists as known."),
		(KNOWN, Fault.AnswersTheCredentialsOfAnotherDevice, "The user name that the provider answered for the device 'known-host-1.example.net' on call number 1 is not the one the harness lists for it (the two differ)."),
		(KNOWN, Fault.LosesThePassword, "The password that the provider answered for the device 'known-host-1.example.net' on call number 1 is not the one the harness lists for it (answered none)."),
		(KNOWN, Fault.AnswersNullOnTheSecondCall, "The provider answered null for the device 'known-host-1.example.net' on call number 2, which the harness lists as known."),

		// One row for each secret member of the credentials: a provider that drops it, or answers the member of another device, fails with a message that names the member and never its value.
		(KNOWN, Fault.LosesThePrivilegedModeSecret, "The enable secret that the provider answered for the device 'known-host-1.example.net' on call number 1 is not the one the harness lists for it (answered none)."),
		(KNOWN, Fault.LosesThePrivateKey, "The private key that the provider answered for the device 'known-host-1.example.net' on call number 1 is not the one the harness lists for it (answered none)."),
		(KNOWN, Fault.LosesThePassphrase, "The private key passphrase that the provider answered for the device 'known-host-1.example.net' on call number 1 is not the one the harness lists for it (answered none)."),
		(KNOWN, Fault.AnswersAnotherDevicesPassword, "The password that the provider answered for the device 'known-host-1.example.net' on call number 1 is not the one the harness lists for it (the two differ)."),
		(KNOWN, Fault.AnswersAnotherDevicesPrivilegedModeSecret, "The enable secret that the provider answered for the device 'known-host-1.example.net' on call number 1 is not the one the harness lists for it (the two differ)."),
		(KNOWN, Fault.AnswersAnotherDevicesPrivateKey, "The private key that the provider answered for the device 'known-host-1.example.net' on call number 1 is not the one the harness lists for it (the two differ)."),
		(KNOWN, Fault.AnswersAnotherDevicesPassphrase, "The private key passphrase that the provider answered for the device 'known-host-1.example.net' on call number 1 is not the one the harness lists for it (the two differ)."),
		(UNKNOWN, Fault.AnswersCredentialsForAnUnknownDevice, "The provider answered credentials for the device 'unknown-host.example.net', which the harness lists as unknown: it must answer null so that the client falls back to the options."),
		(UNKNOWN, Fault.ThrowsForAnUnknownDevice, "GetCredentialsAsync for the unknown device 'unknown-host.example.net' threw KeyNotFoundException; a provider answers credentials or null, and throws only for a failure of its own infrastructure."),
		(CONCURRENT, Fault.AnswersNullToKnownDevicesInFlightTogether, "answered null for the device 'known-host-"),
		(CANCELLED, Fault.AnswersTheWrongDeviceOnACancelledToken, "after a call with a cancelled token that completed is not the one the harness lists for it"),
		(CANCELLED, Fault.ThrowsOnACancelledToken, "GetCredentialsAsync with a cancelled token threw InvalidOperationException, but it must cancel or complete."),
		(CANCELLED, Fault.AnswersCredentialsForAnUnknownDeviceOnACancelledToken, "The provider answered credentials for the unknown device 'unknown-host.example.net' when it was asked with a cancelled token: it must answer null or cancel."),
		(CANCELLED, Fault.AnswersNullOnACancelledToken, "The provider answered null for the device 'known-host-1.example.net' after a call with a cancelled token that completed, which the harness lists as known."),
	];

	/// <summary>Gets the failing examples: the scenario that must fail and the name of the fault.</summary>
	/// <value>One row for each example.</value>
	public static TheoryData<string, string> Failures
	{
		get
		{
			TheoryData<string, string> rows = new();
			foreach ((string scenario, Fault fault, _) in _failures)
			{
				rows.Add(scenario, fault.ToString());
			}

			return rows;
		}
	}

	/// <summary>Gets the scenarios of the suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios => [.. DeviceCredentialProviderContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a provider that keeps the contract passes every scenario, so that a failure below is caused by the one place where it was broken.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnAProviderThatKeepsTheContract_Passes(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => DeviceCredentialProviderContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a provider broken in one place fails the scenario of that place with a message that starts with the name of the scenario and says where, and that the message never carries a credential.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="faultName">The name of the fault.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Failures))]
	public async Task Scenario_OnABrokenProvider_FailsWithTheNameOfTheScenario(string scenario, string faultName)
	{
		// Arrange
		Fault fault = Enum.Parse<Fault>(faultName);
		string expected = _failures.Single(row => row.Scenario == scenario && row.Fault == fault).Message;
		await using BrokenHarness harness = new(fault);

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => DeviceCredentialProviderContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("pass-", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("enable-", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("key-", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("phrase-", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a provider that cancels a call that it is given with a cancelled token passes every scenario: the interface lets the call observe the token, and this is the run that reaches the branch of the
	/// scenario for a cancellation.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnAProviderThatCancelsACancelledCall_Passes(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.CancelsOnACancelledToken);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => DeviceCredentialProviderContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that every scenario has at least one failing example.
	/// </summary>
	[Fact]
	public void Failures_CoverEveryScenario()
	{
		// Arrange
		string[] covered = [.. _failures.Select(static row => row.Scenario).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		string[] scenarios = [.. DeviceCredentialProviderContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(scenarios, covered);
	}

	/// <summary>
	/// Verifies the scenarios of the suite by a fixed list, so that a scenario cannot be dropped from the list without a test failing, and that every clause is a sentence.
	/// </summary>
	[Fact]
	public void Scenarios_AreTheFourOfTheContract_WithAClause()
	{
		// Assert
		Assert.Equal([KNOWN, UNKNOWN, CONCURRENT, CANCELLED], DeviceCredentialProviderContractScenarios.All.Select(static scenario => scenario.Name));
		Assert.All(DeviceCredentialProviderContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}

	/// <summary>
	/// Verifies that a harness that lists no known device has every scenario that needs one reported as not applicable, never as passed.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(KNOWN)]
	[InlineData(CONCURRENT)]
	[InlineData(CANCELLED)]
	public async Task Scenario_OnAHarnessWithoutKnownDevices_IsNotApplicable(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None) { WithoutKnown = true };

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => DeviceCredentialProviderContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("lists no device that the provider has credentials for", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an unknown or blank scenario name is refused.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownOrBlankName_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentException>(static () => DeviceCredentialProviderContractScenarios.Find("No_Such_Scenario"));
		Assert.Throws<ArgumentException>(static () => DeviceCredentialProviderContractScenarios.Find(" "));
		Assert.Throws<ArgumentNullException>(static () => DeviceCredentialProviderContractScenarios.Find(null!));
	}

	private sealed class BrokenHarness(Fault fault) : IDeviceCredentialProviderContractHarness
	{
		private static readonly DeviceTarget _first = new(FIRST_HOST, 22, "linux", "known-1");

		private static readonly DeviceTarget _second = new("known-host-2.example.net", 22, "linux", "known-2");

		private static readonly DeviceCredentials _firstCredentials = new("user-1", "pass-1", "enable-1", "key-1", "phrase-1");

		private static readonly DeviceCredentials _secondCredentials = new("user-2", "pass-2", "enable-2", "key-2", "phrase-2");

		public bool WithoutKnown { get; init; }

		public IDeviceCredentialProvider Provider { get; } = new BrokenProvider(fault, new Dictionary<string, DeviceCredentials>(StringComparer.Ordinal)
		{
			[_first.Host] = _firstCredentials,
			[_second.Host] = _secondCredentials,
		});

		public IReadOnlyList<KnownDeviceCredentials> Known => WithoutKnown ? [] : [new(_first, _firstCredentials), new(_second, _secondCredentials)];

		public IReadOnlyList<DeviceTarget> Unknown { get; } = [new DeviceTarget(UNKNOWN_HOST, 22, "linux", "unknown-1")];

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class BrokenProvider(Fault fault, Dictionary<string, DeviceCredentials> credentials) : IDeviceCredentialProvider
	{
		private DeviceCredentials AnotherDevice(DeviceCredentials? mine) => credentials.Values.First(other => !ReferenceEquals(other, mine));

		private readonly TaskCompletionSource _firstPair = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _calls;

		private int _knownInFlight;

		public async ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(target);

			bool known = credentials.TryGetValue(target.Host, out DeviceCredentials? mine);
			int call = target.Host == FIRST_HOST ? Interlocked.Increment(ref _calls) : 0;
			if (cancellationToken.IsCancellationRequested)
			{
				if (fault == Fault.ThrowsOnACancelledToken)
				{
					throw new InvalidOperationException("cancelled");
				}

				if (fault == Fault.CancelsOnACancelledToken)
				{
					throw new OperationCanceledException(cancellationToken);
				}

				if (fault == Fault.AnswersNullOnACancelledToken && known)
				{
					return null;
				}

				if (fault == Fault.AnswersTheWrongDeviceOnACancelledToken && known)
				{
					return credentials.Values.First(other => !ReferenceEquals(other, mine));
				}

				if (fault == Fault.AnswersCredentialsForAnUnknownDeviceOnACancelledToken && !known)
				{
					return credentials.Values.First();
				}
			}

			if (!known)
			{
				return fault switch
				{
					Fault.AnswersCredentialsForAnUnknownDevice => credentials.Values.First(),
					Fault.ThrowsForAnUnknownDevice => throw new KeyNotFoundException("no credentials"),
					_ => null,
				};
			}

			if (fault == Fault.AnswersNullForAKnownDevice || (fault == Fault.AnswersNullOnTheSecondCall && call == 2))
			{
				return null;
			}

			int number = fault == Fault.AnswersNullToKnownDevicesInFlightTogether ? Interlocked.Increment(ref _knownInFlight) : int.MaxValue;
			if (number <= 2)
			{
				// The first two calls for a known device are the pair: the first waits until the second arrives, so two calls are in flight together whatever the clock or the order in which the callers start; both are answered
				// with nothing. No other call waits.
				if (number == 1)
				{
					await _firstPair.Task.WaitAsync(cancellationToken);
				}
				else
				{
					_firstPair.SetResult();
				}

				return null;
			}

			return fault switch
			{
				Fault.AnswersTheCredentialsOfAnotherDevice => credentials.Values.First(other => !ReferenceEquals(other, mine)),
				Fault.LosesThePassword => mine! with { Password = null },
				Fault.LosesThePrivilegedModeSecret => mine! with { PrivilegedModeSecret = null },
				Fault.LosesThePrivateKey => mine! with { PrivateKey = null },
				Fault.LosesThePassphrase => mine! with { PrivateKeyPassphrase = null },
				Fault.AnswersAnotherDevicesPassword => mine! with { Password = AnotherDevice(mine).Password },
				Fault.AnswersAnotherDevicesPrivilegedModeSecret => mine! with { PrivilegedModeSecret = AnotherDevice(mine).PrivilegedModeSecret },
				Fault.AnswersAnotherDevicesPrivateKey => mine! with { PrivateKey = AnotherDevice(mine).PrivateKey },
				Fault.AnswersAnotherDevicesPassphrase => mine! with { PrivateKeyPassphrase = AnotherDevice(mine).PrivateKeyPassphrase },
				_ => mine,
			};
		}
	}
}
