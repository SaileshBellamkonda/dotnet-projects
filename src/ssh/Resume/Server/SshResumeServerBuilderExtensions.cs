// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Server.Handlers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Resume.Server;

/// <summary>
/// The verb of session resume on a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshResumeServerBuilderExtensions
{
	/// <summary>Enables session resume on a server.</summary>
	/// <typeparam name="TBuilder">The builder of a server.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="configure">Changes its settings, or <see langword="null"/> to keep the defaults.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <remarks>
	/// The server tells its clients that it can resume and takes their channels of the resume type. The client has to
	/// enable it too. To the authorization policy, the audit and the session recorder those channels are session channels.
	/// </remarks>
	/// <exception cref="ArgumentException">
	/// Thrown when an argument is <see langword="null"/>, the owner is blank or the builder is not of a server.
	/// </exception>
	public static TBuilder AddSessionResumeServer<TBuilder>(this TBuilder builder, string owner, Action<SshResumeServerOptions>? configure = null)
		where TBuilder : ISshBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		if (builder.Role != SshBuilderRole.Server)
		{
			throw new ArgumentException("This is the server half of session resume.", nameof(builder));
		}

		string? name = builder.Name;
		OptionsBuilder<SshResumeServerOptions> options = builder.Services.AddOptions<SshResumeServerOptions>(name ?? Options.DefaultName);

		if (configure is not null)
		{
			options.Configure(configure);
		}

		options.Validate(IsInRange, "A setting of session resume is out of range.").ValidateOnStart();
		builder.ConfigureTransport(transport => transport.AddExtension(owner, new SshResumeServerAnnouncement()));
		// One keeper for the server, so that the handlers of every configuration and the process that decides share it.
		if (name is null)
		{
			builder.Services.TryAddSingleton<ISshServerResumeStore>(provider => Keeper(provider, name));
		}
		else
		{
			builder.Services.TryAddKeyedSingleton<ISshServerResumeStore>(name, (provider, _) => Keeper(provider, name));
		}

		builder.ConfigureChannels(channels => channels.AddChannelHandler(
			owner,
			SshResumeNames.EXTENSION,
			provider => new SshResumeServerHandler(name is null
				? provider.GetRequiredService<ISshServerResumeStore>()
				: provider.GetRequiredKeyedService<ISshServerResumeStore>(name))));

		return builder;
	}

	private static SshResumeSessionStore Keeper(IServiceProvider provider, string? name) => new(
		provider.GetRequiredService<IOptionsMonitor<SshResumeServerOptions>>().Get(name ?? Options.DefaultName),
		provider.GetService<TimeProvider>() ?? TimeProvider.System);

	private static bool IsInRange(SshResumeServerOptions settings) =>
		settings.ReplayBufferSize is >= SshResumeOptions.MINIMUM_REPLAY_BUFFER_SIZE and <= SshResumeOptions.MAXIMUM_REPLAY_BUFFER_SIZE
		&& settings.HeldSessionLifetime > TimeSpan.Zero
		&& settings.HeldSessionLifetime <= TimeSpan.FromHours(24)
		&& settings.MaximumSessionsPerUser > 0
		&& settings.MaximumHeldSessionsPerUser >= 0
		&& settings.MaximumSessions > 0
		&& settings.MaximumHeldSessions >= 0;
}
