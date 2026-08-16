// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Ssh.Internal;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Extension methods for registering SSH and SFTP steps in Workflow.
/// </summary>
/// <remarks>
/// Registers <see cref="ISshSteps"/> and <see cref="ISftpSteps"/> implementations with the DI container and
/// discovers their annotated step methods for the Workflow worker. Supports keyed and non-keyed registration for
/// multi-target scenarios: a keyed registration determines which set of configured credentials a workflow reaches,
/// since the runtime step name is prefixed with the service key.
/// </remarks>
/// <example>
/// <code>
/// // Register SSH and SFTP steps with a service key for a specific credential domain
/// builder.AddSshSteps("Jumpbox");
///
/// // Register default SSH and SFTP steps
/// builder.AddSshSteps();
/// </code>
/// </example>
/// <seealso cref="IWorkflowWorkerBuilder"/>
/// <seealso cref="ISshSteps"/>
/// <seealso cref="ISftpSteps"/>
/// <seealso cref="SshOptions"/>
public static class WorkflowStepsSshWorkerBuilderExtensions
{
	/// <summary>
	/// Registers SSH and SFTP steps with the Workflow worker builder, enabling remote command execution and file
	/// transfer within workflows.
	/// </summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> instance to configure.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection, selecting a distinct <see cref="SshOptions"/> credential domain.</param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts and the <see cref="SshOptions"/> of the registration have no <see cref="SshOptions.Username"/>.</exception>
	/// <remarks>
	/// The required <see cref="SshOptions.Username"/> of the options selected by <paramref name="serviceKey"/> is validated when the host starts
	/// (<c>ValidateOnStart</c>), so a missing value fails the start instead of the first step run. The default registration reads
	/// <see cref="IOptions{TOptions}"/>, whose value is computed once per container and is not reloaded; a keyed registration reads the current value of
	/// <see cref="IOptionsMonitor{TOptions}"/> for its key.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddSshSteps(
		this IWorkflowWorkerBuilder builder,
		string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The [Required] attributes are not evaluated by the options system itself: validate the same rule when the host starts.
		_ = builder.Services.AddOptions<SshOptions>(string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey)
			.Validate(static options => !string.IsNullOrWhiteSpace(options.Username), "SshOptions.Username is required.")
			.ValidateOnStart();

		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			builder.Services.TryAddTransient<ISshSteps>(provider =>
			{
				IOptions<SshOptions> sshOptionsSnapshot = provider.GetRequiredService<IOptions<SshOptions>>();
				ILogger<SshSteps>? logger = provider.GetService<ILogger<SshSteps>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				return new SshSteps(sshOptionsSnapshot.Value, logger, meterFactory);
			});

			builder.Services.TryAddTransient<ISftpSteps>(provider =>
			{
				IOptions<SshOptions> sshOptionsSnapshot = provider.GetRequiredService<IOptions<SshOptions>>();
				ILogger<SftpSteps>? logger = provider.GetService<ILogger<SftpSteps>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				return new SftpSteps(sshOptionsSnapshot.Value, logger, meterFactory);
			});
		}
		else
		{
			builder.Services.TryAddKeyedTransient<ISshSteps>(serviceKey, (provider, _) =>
			{
				IOptionsMonitor<SshOptions> sshOptionsSnapshot = provider.GetRequiredService<IOptionsMonitor<SshOptions>>();
				SshOptions sshOptions = sshOptionsSnapshot.Get(serviceKey);
				ILogger<SshSteps>? logger = provider.GetService<ILogger<SshSteps>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				return new SshSteps(sshOptions, logger, meterFactory);
			});

			builder.Services.TryAddKeyedTransient<ISftpSteps>(serviceKey, (provider, _) =>
			{
				IOptionsMonitor<SshOptions> sshOptionsSnapshot = provider.GetRequiredService<IOptionsMonitor<SshOptions>>();
				SshOptions sshOptions = sshOptionsSnapshot.Get(serviceKey);
				ILogger<SftpSteps>? logger = provider.GetService<ILogger<SftpSteps>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				return new SftpSteps(sshOptions, logger, meterFactory);
			});
		}

		// AddAnnotatedStepsFromInterface is per-interface, so both must be registered with the worker builder; the
		// second call's return value is the one that carries both registrations forward.
		builder.AddAnnotatedStepsFromInterface<ISshSteps>(serviceKey);
		return builder.AddAnnotatedStepsFromInterface<ISftpSteps>(serviceKey);
	}
}
