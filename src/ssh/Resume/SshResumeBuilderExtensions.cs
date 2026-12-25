// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Resume;

/// <summary>
/// The verb of session resume on a client.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshResumeBuilderExtensions
{
	/// <summary>Enables session resume on a client and adds <see cref="ISshResumableClient"/>.</summary>
	/// <typeparam name="TBuilder">The builder of a client.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="configure">Changes its settings, or <see langword="null"/> to keep the defaults.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <remarks>
	/// The server has to enable it too, with the package of the server half. The client of a named builder is a keyed
	/// service of that name.
	/// </remarks>
	/// <exception cref="ArgumentException">
	/// Thrown when an argument is <see langword="null"/>, the owner is blank or the builder is not of a client.
	/// </exception>
	public static TBuilder AddSessionResume<TBuilder>(this TBuilder builder, string owner, Action<SshResumeOptions>? configure = null)
		where TBuilder : ISshBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		if (builder.Role != SshBuilderRole.Client)
		{
			throw new ArgumentException("This is the client half of session resume.", nameof(builder));
		}

		string? name = builder.Name;
		OptionsBuilder<SshResumeOptions> options = builder.Services.AddOptions<SshResumeOptions>(name ?? Options.DefaultName);

		if (configure is not null)
		{
			options.Configure(configure);
		}

		options
			.Validate(
				static settings => settings.ReplayBufferSize is >= SshResumeOptions.MINIMUM_REPLAY_BUFFER_SIZE and <= SshResumeOptions.MAXIMUM_REPLAY_BUFFER_SIZE,
				"The replay buffer size is out of range.")
			.ValidateOnStart();
		builder.ConfigureTransport(transport => transport.AddExtension(owner, new SshResumeAnnouncement()));

		if (name is null)
		{
			builder.Services.TryAddSingleton<ISshResumableClient>(provider => new SshResumableClient(provider, name: null));
		}
		else
		{
			builder.Services.TryAddKeyedSingleton<ISshResumableClient>(name, (provider, _) => new SshResumableClient(provider, name));
		}

		return builder;
	}
}
