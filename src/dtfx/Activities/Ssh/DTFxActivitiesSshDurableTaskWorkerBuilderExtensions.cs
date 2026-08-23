// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Ssh.Internal;

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Extension methods for registering SSH and SFTP activities in DTFx.
/// </summary>
/// <remarks>
/// <para>
/// Registers <see cref="ISshActivities"/> and <see cref="ISftpActivities"/> implementations with the DI container
/// and discovers their annotated activity methods for the DTFx worker. Supports keyed and non-keyed registration for
/// multi-target scenarios: a keyed registration determines which set of configured credentials an orchestration
/// reaches, since the runtime activity name is prefixed with the service key.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Register SSH and SFTP activities with a service key for a specific credential domain
/// builder.AddSshActivities("Jumpbox");
///
/// // Register default SSH and SFTP activities
/// builder.AddSshActivities();
/// </code>
/// </example>
/// <seealso cref="IDurableTaskWorkerBuilder"/>
/// <seealso cref="ISshActivities"/>
/// <seealso cref="ISftpActivities"/>
/// <seealso cref="SshOptions"/>
public static class DTFxActivitiesSshDurableTaskWorkerBuilderExtensions
{
	/// <summary>
	/// Registers SSH and SFTP activities with the DTFx worker builder, enabling remote command execution and file
	/// transfer within durable orchestrations.
	/// </summary>
	/// <param name="builder">The <see cref="IDurableTaskWorkerBuilder"/> instance to configure.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection, selecting a distinct <see cref="SshOptions"/> credential domain.</param>
	/// <returns>The <see cref="IDurableTaskWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static IDurableTaskWorkerBuilder AddSshActivities(
		this IDurableTaskWorkerBuilder builder,
		string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			builder.Services.TryAddTransient<ISshActivities>(provider =>
			{
				IOptions<SshOptions> sshOptionsSnapshot = provider.GetRequiredService<IOptions<SshOptions>>();
				ILogger<SshActivities>? logger = provider.GetService<ILogger<SshActivities>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				return new SshActivities(sshOptionsSnapshot.Value, logger, meterFactory);
			});

			builder.Services.TryAddTransient<ISftpActivities>(provider =>
			{
				IOptions<SshOptions> sshOptionsSnapshot = provider.GetRequiredService<IOptions<SshOptions>>();
				ILogger<SftpActivities>? logger = provider.GetService<ILogger<SftpActivities>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				return new SftpActivities(sshOptionsSnapshot.Value, logger, meterFactory);
			});
		}
		else
		{
			builder.Services.TryAddKeyedTransient<ISshActivities>(serviceKey, (provider, _) =>
			{
				IOptionsMonitor<SshOptions> sshOptionsSnapshot = provider.GetRequiredService<IOptionsMonitor<SshOptions>>();
				SshOptions sshOptions = sshOptionsSnapshot.Get(serviceKey);
				ILogger<SshActivities>? logger = provider.GetService<ILogger<SshActivities>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				return new SshActivities(sshOptions, logger, meterFactory);
			});

			builder.Services.TryAddKeyedTransient<ISftpActivities>(serviceKey, (provider, _) =>
			{
				IOptionsMonitor<SshOptions> sshOptionsSnapshot = provider.GetRequiredService<IOptionsMonitor<SshOptions>>();
				SshOptions sshOptions = sshOptionsSnapshot.Get(serviceKey);
				ILogger<SftpActivities>? logger = provider.GetService<ILogger<SftpActivities>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				return new SftpActivities(sshOptions, logger, meterFactory);
			});
		}

		// AddAnnotatedActivitiesFromInterface is per-interface, so both must be registered with the worker builder;
		// the second call's return value is the one that carries both registrations forward.
		builder.AddAnnotatedActivitiesFromInterface<ISshActivities>(serviceKey);
		return builder.AddAnnotatedActivitiesFromInterface<ISftpActivities>(serviceKey);
	}
}
