// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Extension methods on the NetTiller builder that select where the configuration archive keeps its versions.
/// </summary>
/// <remarks>
/// <para>
/// Each verb registers, for the credential domain of the builder, the <see cref="IConfigArchiveStore"/>, a <see cref="ConfigArchiver"/> and a
/// <see cref="ConfigDriftAnalyzer"/> that masks intended text with the <see cref="NetTillerOptions.SecretLinePatterns"/> of that domain. A keyed domain gets keyed
/// services under its service key. The last store that is selected for a domain wins.
/// </para>
/// <para>
/// The <see cref="ConfigArchiveOptions"/> of a domain are the options of its service key. They are validated when the host starts, else when they are first read.
/// </para>
/// </remarks>
public static class ConfigArchiveBuilderExtensions
{
	/// <summary>The owner that the verbs record in the feature log: the full name of this assembly.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Management.Archive";

	/// <summary>The seam under which the selected store is recorded.</summary>
	internal const string SEAM = "config-archive";

	/// <summary>Uses a Git repository below a directory as the configuration archive.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="rootDirectory">The absolute path of the directory of the archive.</param>
	/// <param name="configure">Changes the archive options, or <see langword="null"/> to keep the defaults.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="rootDirectory"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="rootDirectory"/> is blank or not an absolute path.</exception>
	/// <remarks>The store is a <see cref="GitConfigArchiveStore"/>, which needs Git 2.28 or later.</remarks>
	public static INetTillerBuilder UseGitArchive(this INetTillerBuilder builder, string rootDirectory, Action<ConfigArchiveOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);

		// A relative path would move the archive with the working directory of the host.
		if (!Path.IsPathFullyQualified(rootDirectory))
		{
			throw new ArgumentException("The directory of the configuration archive must be an absolute path.", nameof(rootDirectory));
		}

		string optionsName = builder.Name ?? Options.DefaultName;
		Register(builder, configure);
		_ = builder.Services.AddKeyedSingleton<IConfigArchiveStore>(
			builder.Name,
			(provider, _) => new GitConfigArchiveStore(rootDirectory, OptionsOf(provider, optionsName), LoggerOf<GitConfigArchiveStore>(provider)));
		FeatureOperations.Select(builder, OWNER, SEAM, FeatureNames.OfType(typeof(GitConfigArchiveStore)), FeatureScope.Domain);
		return builder;
	}

	/// <summary>Uses a store of the host as the configuration archive.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="store">The store. The container does not dispose it.</param>
	/// <param name="configure">Changes the archive options, or <see langword="null"/> to keep the defaults.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="store"/> is <see langword="null"/>.</exception>
	public static INetTillerBuilder UseArchive(this INetTillerBuilder builder, IConfigArchiveStore store, Action<ConfigArchiveOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(store);

		Register(builder, configure);
		_ = builder.Services.AddKeyedSingleton(builder.Name, store);
		FeatureOperations.Select(builder, OWNER, SEAM, FeatureNames.OfType(store.GetType()), FeatureScope.Domain);
		return builder;
	}

	/// <summary>Uses a store that the container creates as the configuration archive, for a store that needs services of the host.</summary>
	/// <typeparam name="TStore">The type of the store, which the feature log names.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="factory">Creates the store from the services and the archive options. The container disposes a disposable store.</param>
	/// <param name="configure">Changes the archive options, or <see langword="null"/> to keep the defaults.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="factory"/> is <see langword="null"/>.</exception>
	public static INetTillerBuilder UseArchive<TStore>(this INetTillerBuilder builder, Func<IServiceProvider, ConfigArchiveOptions, TStore> factory, Action<ConfigArchiveOptions>? configure = null)
		where TStore : class, IConfigArchiveStore
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(factory);

		string optionsName = builder.Name ?? Options.DefaultName;
		Register(builder, configure);
		_ = builder.Services.AddKeyedSingleton<IConfigArchiveStore>(builder.Name, (provider, _) => factory(provider, OptionsOf(provider, optionsName)));
		FeatureOperations.Select(builder, OWNER, SEAM, FeatureNames.OfType(typeof(TStore)), FeatureScope.Domain);
		return builder;
	}

	// Everything but the store, whose earlier registration is removed for the caller to add its own.
	private static void Register(INetTillerBuilder builder, Action<ConfigArchiveOptions>? configure)
	{
		IServiceCollection services = builder.Services;
		string? key = builder.Name;
		string optionsName = key ?? Options.DefaultName;

		OptionsBuilder<ConfigArchiveOptions> options = services.AddOptions<ConfigArchiveOptions>(optionsName).ValidateOnStart();
		if (configure is not null)
		{
			_ = options.Configure(configure);
		}

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ConfigArchiveOptions>, ConfigArchiveOptionsValidator>());
		_ = services.RemoveAllKeyed<IConfigArchiveStore>(key);
		services.TryAddKeyedSingleton(
			key,
			(provider, _) => new ConfigArchiver(
				provider.GetRequiredKeyedService<IConfigArchiveStore>(key),
				provider.GetRequiredService<ConfigNormalizer>(),
				OptionsOf(provider, optionsName),
				provider.GetRequiredService<TimeProvider>(),
				LoggerOf<ConfigArchiver>(provider)));
		services.TryAddKeyedSingleton(
			key,
			(provider, _) => new ConfigDriftAnalyzer(
				provider.GetRequiredKeyedService<IConfigArchiveStore>(key),
				provider.GetRequiredService<ConfigNormalizer>(),
				OptionsOf(provider, optionsName),
				provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(optionsName),
				provider.GetRequiredService<TimeProvider>()));
	}

	private static ConfigArchiveOptions OptionsOf(IServiceProvider provider, string name) =>
		provider.GetRequiredService<IOptionsMonitor<ConfigArchiveOptions>>().Get(name);

	private static ILogger<T> LoggerOf<T>(IServiceProvider provider) => provider.GetService<ILogger<T>>() ?? NullLogger<T>.Instance;
}
