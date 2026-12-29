// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// The verbs of server administration.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshAdministrationBuilderExtensions
{
	private const string ADMINISTRATION_SEAM = "administration";
	private const string AUTHORIZER_SEAM = "administration-authorizer";
	private const string WATCH_POLICY_SEAM = "session-watch-policy";
	private const string TRANSPORT_SEAM = "administration-transport";

	/// <summary>Adds <see cref="ISshServerAdministration"/> to the server.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="configure">Changes its settings, or <see langword="null"/> to keep the defaults.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAdministration(this ISshServerBuilder builder, string owner, Action<SshServerAdministrationOptions>? configure = null)
	{
		Check(builder, owner);
		IServiceCollection services = builder.Services;
		string? name = builder.Name;
		string optionsName = name ?? Options.DefaultName;
		OptionsBuilder<SshServerAdministrationOptions> options = services.AddOptions<SshServerAdministrationOptions>(optionsName);

		if (configure is not null)
		{
			_ = options.Configure(configure);
		}

		if (SshFeatureOperations.Add(builder, owner, ADMINISTRATION_SEAM, "built-in", SshFeatureScope.Builder))
		{
			_ = options.ValidateOnStart();
			_ = services.AddSingleton<IValidateOptions<SshServerAdministrationOptions>>(provider => new SshAdministrationValidation(provider, name));

			if (name is null)
			{
				services.TryAddSingleton<ISshServerAdministration>(provider => Make(provider, name));
			}
			else
			{
				services.TryAddKeyedSingleton<ISshServerAdministration>(name, (provider, _) => Make(provider, name));
			}

			_ = services.AddSingleton<IHostedService>(provider => new SshAdministrationService(provider, name));
		}

		return builder;
	}

	/// <summary>Selects who may carry out which administration action.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="authorizer">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseAdministrationAuthorizer(this ISshServerBuilder builder, string owner, ISshAdministrationAuthorizer authorizer)
	{
		Check(builder, owner);
		ArgumentNullException.ThrowIfNull(authorizer);

		return Select<ISshAdministrationAuthorizer>(builder, owner, AUTHORIZER_SEAM, KeyOf(authorizer), _ => authorizer);
	}

	/// <summary>Selects who may carry out which administration action, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseAdministrationAuthorizer(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshAdministrationAuthorizer> factory)
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		return Select(builder, owner, AUTHORIZER_SEAM, name, factory);
	}

	/// <summary>Selects who may watch which session.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="policy">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseSessionWatchPolicy(this ISshServerBuilder builder, string owner, ISshSessionWatchPolicy policy)
	{
		Check(builder, owner);
		ArgumentNullException.ThrowIfNull(policy);

		return Select<ISshSessionWatchPolicy>(builder, owner, WATCH_POLICY_SEAM, KeyOf(policy), _ => policy);
	}

	/// <summary>Selects who may watch which session, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseSessionWatchPolicy(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshSessionWatchPolicy> factory)
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		return Select(builder, owner, WATCH_POLICY_SEAM, name, factory);
	}

	/// <summary>Adds a transport that makes administration reachable from outside the process.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="transport">What is added.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAdministrationTransport(this ISshServerBuilder builder, string owner, string name, ISshAdministrationTransport transport)
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(transport);

		return AddTransport(builder, owner, name, _ => transport);
	}

	/// <summary>Adds an administration transport made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAdministrationTransport(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshAdministrationTransport> factory)
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		return AddTransport(builder, owner, name, factory);
	}

	private static void Check(ISshServerBuilder builder, string owner)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
	}

	private static string KeyOf(object item) => item.GetType().FullName ?? item.GetType().Name;

	private static ISshServerBuilder Select<T>(ISshServerBuilder builder, string owner, string seam, string key, Func<IServiceProvider, T> factory)
		where T : class
	{
		SshFeatureOperations.Select(builder, owner, seam, key, SshFeatureScope.Builder);

		// The last selection is the one.
		if (builder.Name is { } name)
		{
			_ = builder.Services.RemoveAllKeyed<T>(name);
			_ = builder.Services.AddKeyedSingleton<T>(name, (provider, _) => factory(provider));
		}
		else
		{
			_ = builder.Services.RemoveAll<T>();
			_ = builder.Services.AddSingleton(factory);
		}

		return builder;
	}

	private static ISshServerBuilder AddTransport(ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshAdministrationTransport> factory)
	{
		if (SshFeatureOperations.Add(builder, owner, TRANSPORT_SEAM, name, SshFeatureScope.Builder, factory))
		{
			_ = builder.Name is { } server
				? builder.Services.AddKeyedSingleton<ISshAdministrationTransport>(server, (provider, _) => factory(provider))
				: builder.Services.AddSingleton(factory);
		}

		return builder;
	}

	private static SshServerAdministration Make(IServiceProvider provider, string? name) => new(
		provider.GetRequiredService<IOptionsMonitor<SshServerAdministrationOptions>>().Get(name ?? Options.DefaultName),
		Of<ISshServerConnections>(provider, name) ?? throw new InvalidOperationException("There is no SSH server to administer."),
		Of<ISshServerSessionOutput>(provider, name) ?? throw new InvalidOperationException("There is no SSH server to administer."),
		Of<ISshServerControl>(provider, name) ?? throw new InvalidOperationException("There is no SSH server to administer."),
		new SshServerReconfiguration(
			provider,
			name,
			provider.GetRequiredService<IOptionsMonitor<SshServerAdministrationOptions>>().Get(name ?? Options.DefaultName).Reconfigure),
		Of<ISshAdministrationAuthorizer>(provider, name),
		Of<ISshSessionWatchPolicy>(provider, name),
		provider.GetSshAuditRecorder(name),
		provider.GetService<TimeProvider>() ?? TimeProvider.System);

	private static T? Of<T>(IServiceProvider provider, string? name)
		where T : class =>
		name is null ? provider.GetService<T>() : provider.GetKeyedService<T>(name);
}
