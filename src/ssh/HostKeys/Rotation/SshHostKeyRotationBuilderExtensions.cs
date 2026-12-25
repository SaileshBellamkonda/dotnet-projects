// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.HostKeys.Rotation;

/// <summary>
/// Turns host key rotation on. Referencing the package adds nothing on its own.
/// </summary>
/// <remarks>
/// <para>
/// A server advertises its plain host keys after authentication and proves them on request. A client asks for proof of
/// the listed keys it does not know and adds them to its known hosts once every signature holds. The server names and
/// the vendor names that came before them are both understood.
/// </para>
/// <para>
/// A client learns keys only on a connection whose plain host key the verifier trusted and the known-hosts store of the
/// client already holds. A connection that an unknown-key policy accepted, or that showed a certificate, teaches
/// nothing. A key marked revoked in the store is neither asked for nor added.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-hostkey-update-02 section 2.
/// </para>
/// </remarks>
public static class SshHostKeyRotationBuilderExtensions
{
	private const string FEATURE_KEY = "host-key-rotation";

	/// <summary>Adds rotation to a client or a server.</summary>
	/// <remarks>
	/// A client and a server of one name each have their own settings. Settings bound under the name of the builder alone
	/// reach neither.
	/// </remarks>
	/// <typeparam name="TBuilder">A client or a server builder.</typeparam>
	/// <param name="builder">The builder. On one that is neither, rotation is added for both sides.</param>
	/// <param name="owner">The assembly or package that turns it on.</param>
	/// <param name="configure">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static TBuilder AddHostKeyRotation<TBuilder>(this TBuilder builder, string owner, Action<SshHostKeyRotationOptions>? configure = null)
		where TBuilder : ISshBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		string? name = builder.Name;
		builder.ConfigureTransport(transport => transport.AddExtension(owner, new SshHostKeysAnnouncement()));

		if (builder.Role != SshBuilderRole.Server)
		{
			AddSettings(builder.Services, ClientSettingsName(name), configure);
			Add<ISshClientConnectionHook, SshClientHostKeyRotation>(builder.Services, name, provider => new SshClientHostKeyRotation(provider, name));
		}

		if (builder.Role != SshBuilderRole.Client)
		{
			AddSettings(builder.Services, ServerSettingsName(name), configure);
			Add<ISshServerConnectionHook, SshServerHostKeyRotation>(builder.Services, name, provider => new SshServerHostKeyRotation(provider, name));
		}

		return builder.RecordFeature(SshFeatureSeams.CONNECTION_HOOK, FEATURE_KEY, SshFeatureAction.Added, SshFeatureScope.Builder, owner);
	}

	// The settings of one name would give a client and a server of that name one limit.
	internal static string ClientSettingsName(string? name) => $"{name ?? Options.DefaultName}#client";

	internal static string ServerSettingsName(string? name) => $"{name ?? Options.DefaultName}#server";

	private static void AddSettings(IServiceCollection services, string settingsName, Action<SshHostKeyRotationOptions>? configure)
	{
		OptionsBuilder<SshHostKeyRotationOptions> options = services.AddOptions<SshHostKeyRotationOptions>(settingsName);

		if (configure is not null)
		{
			options.Configure(configure);
		}

		options
			.Validate(
				static settings => settings.MaximumAdvertisedKeys is >= 1 and <= SshHostKeyRotationOptions.LARGEST_MAXIMUM,
				"The most keys of one advertisement is out of range.")
			.ValidateOnStart();
	}

	// A second call adds no second hook, which would answer the same requests.
	private static void Add<TService, THook>(IServiceCollection services, string? name, Func<IServiceProvider, THook> create)
		where TService : class
		where THook : class, TService
	{
		if (services.Any(descriptor => descriptor.ServiceType == typeof(THook) && Equals(descriptor.ServiceKey, name)))
		{
			return;
		}

		if (name is null)
		{
			services.AddSingleton(create);
			services.AddSingleton<TService>(static provider => provider.GetRequiredService<THook>());
		}
		else
		{
			services.AddKeyedSingleton(name, (provider, _) => create(provider));
			services.AddKeyedSingleton<TService>(name, static (provider, key) => provider.GetRequiredKeyedService<THook>(key));
		}
	}
}
