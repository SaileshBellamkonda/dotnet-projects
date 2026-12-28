// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Crypto.Internal;

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>Extension methods that register the Crypto steps in Workflow.</summary>
public static class WorkflowStepsCryptoWorkerBuilderExtensions
{
	private const string SECRET_MARKER = "secret:";

	private const int MAX_KEY_NAME_LENGTH = 64;

	/// <summary>Registers <see cref="ICryptoSteps"/> and its steps with the Workflow worker builder.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which also names the <see cref="CryptoStepOptions"/> and prefixes the step names; <see langword="null"/> or blank for the
	/// unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts and no <see cref="IConnectionSecrets"/> is registered, the limit is not positive, or a key has an unusable name, no
	/// usage or a value that is not a secret reference.
	/// </exception>
	/// <remarks>
	/// The host registers <see cref="IConnectionSecrets"/>, before or after this call, with <c>AddConnectionSecrets</c> or <c>AddConnections</c>.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddCryptoSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<CryptoStepOptions>(optionsName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSecrets)),
				"The Crypto steps need IConnectionSecrets, which reads their keys: call AddConnectionSecrets or AddConnections.")
			.Validate(static options => options.MaxInputBytes > 0, "CryptoStepOptions.MaxInputBytes must be greater than zero.")
			.Validate(static options => options.Keys.Keys.All(IsKeyName), "A name in CryptoStepOptions.Keys has 1 to 64 ASCII letters, digits, '.', '_' or '-'.")
			.Validate(static options => options.Keys.Values.All(static value => value.Secret.StartsWith(SECRET_MARKER, StringComparison.Ordinal)), "CryptoKeyOptions.Secret must be a secret: reference.")
			.Validate(static options => options.Keys.Values.All(static value => value.Usage is { } usage && Enum.IsDefined(usage)), "CryptoKeyOptions.Usage must be Mac, Sign or Verify.")
			.ValidateOnStart();

		builder.Services.TryAddKeyedTransient<ICryptoSteps>(key, (provider, _) => new CryptoSteps(
			provider.GetRequiredService<IOptionsMonitor<CryptoStepOptions>>().Get(optionsName),
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetService<ILogger<CryptoSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<ICryptoSteps>(serviceKey);
	}

	// A key is read through a connection definition of its name, so the name follows the rule of connection names
	private static bool IsKeyName(string name) =>
		name.Length is > 0 and <= MAX_KEY_NAME_LENGTH && name.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');
}
