// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="IDeviceCredentialProvider"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They check the provider side of the credential seam as <see cref="IDeviceCredentialProvider"/> documents it: a provider answers the credentials of a device it knows, and <see langword="null"/> for a device it does not know,
/// so that the client falls back to the options; callers that ask at the same time for different devices each get the credentials of their own device; and a token that is already cancelled either cancels the call or lets it
/// answer correctly, never anything else. A message names the member of the credentials that differs and never its value.
/// </para>
/// <para>
/// A scenario that finds a clause broken throws <see cref="ContractViolationException"/>, so the message starts with the name of the scenario. The scenarios never read a clock: a scenario that needs calls in flight together
/// brings them together with a handshake. The set uses no reflection and no test framework.
/// </para>
/// </remarks>
public static class DeviceCredentialProviderContractScenarios
{
	private const int ROUNDS = 4;

	/// <summary>Lists the scenarios of the credential provider contract.</summary>
	/// <value>The scenarios, in the order of the contract: a known device, an unknown device, concurrency, cancellation.</value>
	public static IReadOnlyList<ContractScenario<IDeviceCredentialProviderContractHarness>> All { get; } =
	[
		new("GetCredentialsAsync_ForAKnownDevice_ReturnsItsCredentials", "A provider answers the credentials it has for a device it knows, every member as it is to be used, and the same credentials every time it is asked.", KnownAsync),
		new("GetCredentialsAsync_ForAnUnknownDevice_AnswersNullToFallBack", "A provider answers null for a device it has no credentials for, so that the client falls back to the credentials of the options: it neither throws nor answers the credentials of another device.", UnknownAsync),
		new("GetCredentialsAsync_ForSeveralDevicesAtOnce_AnswersEachItsOwn", "A provider is shared by every caller, so callers that ask at the same time for different devices each get the credentials of their own device, and null for a device that is not known.", ConcurrentAsync),
		new("GetCredentialsAsync_WithACancelledToken_CancelsOrAnswersCorrectly", "GetCredentialsAsync with a token that is already cancelled throws OperationCanceledException or answers as it would with a live token; it never fails otherwise and never answers the credentials of another device.", CancelledAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<IDeviceCredentialProviderContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<IDeviceCredentialProviderContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no credential provider contract scenario named '{name}'.", nameof(name));
	}

	private static async Task KnownAsync(IDeviceCredentialProviderContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Known.Count > 0, "The harness lists no device that the provider has credentials for.");

		foreach (KnownDeviceCredentials known in harness.Known)
		{
			for (int round = 1; round <= ROUNDS; round++)
			{
				DeviceCredentials? answer = await AskAsync(harness.Provider, known.Target, $"GetCredentialsAsync for the device '{known.Target.Host}'", cancellationToken).ConfigureAwait(false);
				AssertSame(known, answer, $"on call number {round}");
			}
		}
	}

	private static async Task UnknownAsync(IDeviceCredentialProviderContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Unknown.Count > 0, "The harness lists no device that the provider has no credentials for.");

		foreach (DeviceTarget target in harness.Unknown)
		{
			DeviceCredentials? answer = await AskAsync(harness.Provider, target, $"GetCredentialsAsync for the unknown device '{target.Host}'", cancellationToken).ConfigureAwait(false);
			ContractCheck.True(answer is null, $"The provider answered credentials for the device '{target.Host}', which the harness lists as unknown: it must answer null so that the client falls back to the options.");
		}
	}

	private static async Task ConcurrentAsync(IDeviceCredentialProviderContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Known.Count > 0, "The harness lists no device that the provider has credentials for.");

		List<Func<Task>> callers = [];
		for (int round = 0; round < ROUNDS; round++)
		{
			foreach (KnownDeviceCredentials known in harness.Known)
			{
				callers.Add(async () => AssertSame(known, await harness.Provider.GetCredentialsAsync(known.Target, CancellationToken.None).ConfigureAwait(false), "from a concurrent call"));
			}

			foreach (DeviceTarget target in harness.Unknown)
			{
				callers.Add(async () => ContractCheck.True(await harness.Provider.GetCredentialsAsync(target, CancellationToken.None).ConfigureAwait(false) is null, $"A concurrent GetCredentialsAsync answered credentials for the unknown device '{target.Host}': it must answer null."));
			}
		}

		await SeamContractSupport.RunTogetherAsync(callers, "concurrent calls from several callers", cancellationToken).ConfigureAwait(false);
	}

	private static async Task CancelledAsync(IDeviceCredentialProviderContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Known.Count > 0, "The harness lists no device that the provider has credentials for.");

		foreach (KnownDeviceCredentials known in harness.Known)
		{
			(bool completed, DeviceCredentials? answer) = await SeamContractSupport.CancelsOrCompletesAsync(token => harness.Provider.GetCredentialsAsync(known.Target, token).AsTask(), "GetCredentialsAsync").ConfigureAwait(false);
			if (completed)
			{
				AssertSame(known, answer, "after a call with a cancelled token that completed");
			}
		}

		foreach (DeviceTarget target in harness.Unknown)
		{
			(bool completed, DeviceCredentials? answer) = await SeamContractSupport.CancelsOrCompletesAsync(token => harness.Provider.GetCredentialsAsync(target, token).AsTask(), "GetCredentialsAsync").ConfigureAwait(false);
			ContractCheck.False(completed && answer is not null, $"The provider answered credentials for the unknown device '{target.Host}' when it was asked with a cancelled token: it must answer null or cancel.");
		}
	}

	private static async Task<DeviceCredentials?> AskAsync(IDeviceCredentialProvider provider, DeviceTarget target, string subject, CancellationToken cancellationToken)
	{
		try
		{
			return await ContractCheck.CompletesWithinAsync(provider.GetCredentialsAsync(target, cancellationToken).AsTask(), TimeSpan.FromSeconds(30), subject, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			throw ContractCheck.Fail($"{subject} threw {ex.GetType().Name}; a provider answers credentials or null, and throws only for a failure of its own infrastructure.");
		}
	}

	// A message names the member that differs and never its value, because the members are secrets.
	private static void AssertSame(KnownDeviceCredentials known, DeviceCredentials? answer, string when)
	{
		string device = known.Target.Host;
		ContractCheck.True(answer is not null, $"The provider answered null for the device '{device}' {when}, which the harness lists as known.");
		DeviceCredentials expected = known.Credentials;
		(string Member, string? Expected, string? Actual)[] members =
		[
			("user name", expected.Username, answer!.Username),
			("password", expected.Password, answer.Password),
			("enable secret", expected.PrivilegedModeSecret, answer.PrivilegedModeSecret),
			("private key", expected.PrivateKey, answer.PrivateKey),
			("private key passphrase", expected.PrivateKeyPassphrase, answer.PrivateKeyPassphrase),
		];

		foreach ((string member, string? wanted, string? actual) in members)
		{
			ContractCheck.True(string.Equals(wanted, actual, StringComparison.Ordinal), $"The {member} that the provider answered for the device '{device}' {when} is not the one the harness lists for it ({(wanted is null ? "expected none" : actual is null ? "answered none" : "the two differ")}).");
		}
	}
}
