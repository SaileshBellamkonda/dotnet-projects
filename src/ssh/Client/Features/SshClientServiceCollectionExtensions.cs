// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connection;
using GoldBull.Ssh.Client.Pooling;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Client.Features;

/// <summary>
/// Starts the set-up of a client in a container.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshClientServiceCollectionExtensions
{
	// The options are one item, which the update verb changes.
	internal const string OPTIONS_KEY = "client-authentication";
	internal const string POOL_OPTIONS_KEY = "connection-pool";
	internal const string RECONNECT_OPTIONS_KEY = "reconnect";
	internal const string KEEPALIVE_OPTIONS_KEY = "keepalive";

	// The longest a timer takes.
	private static readonly TimeSpan _longest = TimeSpan.FromDays(49);

	private const string OWNER = "GoldBull.Ssh.Client";

	/// <summary>Adds the services of one client, with the built-in features in force.</summary>
	/// <param name="services">The services of the container.</param>
	/// <param name="name">The name of the client, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The builder of that client.</returns>
	/// <remarks>
	/// <para>
	/// It does what <c>AddSsh</c> does and registers the client, its
	/// connection pool and its session client under the name. Calling it again with the same name adds nothing.
	/// </para>
	/// <para>
	/// What measures time, the pool and its policies among it, reads the <see cref="TimeProvider"/> of the container,
	/// and the system clock when none is registered. A plug-in that measures time takes it from there too.
	/// </para>
	/// <para>
	/// The client logs through the <c>ILoggerFactory</c> of the container, and nothing when none is registered. It
	/// reports spans and metrics under the activity source and the meter <c>GoldBull.Ssh.Client</c>.
	/// </para>
	/// <para>
	/// The channel handlers, channel request handlers, global request handlers and subsystems registered under the name
	/// on this client's builder, or for both sides, serve the connections of the client; those of a server's builder never
	/// do. A handler of <c>exit-status</c> or <c>exit-signal</c> is called after the
	/// client kept the report. A client accepts no <c>session</c> channel and starts no program or subsystem for a server,
	/// whatever is registered.
	/// </para>
	/// <para>
	/// A server registered under the same name shares everything else, the algorithms among it.
	/// </para>
	/// </remarks>
	public static ISshClientBuilder AddSshClient(this IServiceCollection services, string? name = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddSsh(name);
		SshClientBuilder builder = new(services, name);
		SshClientSetup setup = SshClientSetup.For(services);

		if (!setup.TryAddClient(name))
		{
			return builder;
		}

		services.AddOptions<SshClientAuthenticationOptions>(name ?? Options.DefaultName)
			.Validate(
				static options => options.MaximumBanners >= 0
					&& options.MaximumBannerLength >= 0
					&& options.MaximumPromptRounds >= 0
					&& options.MaximumPrompts >= 0
					&& options.MaximumPasswordChangeRounds >= 0,
				"The bounds of authentication are not negative.")
			.ValidateOnStart();
		builder.RecordFeature(SshClientFeatureSeams.AUTHENTICATION_OPTIONS, OPTIONS_KEY, SshFeatureAction.Added, SshFeatureScope.Builder, OWNER);
		services.AddOptions<SshPoolOptions>(name ?? Options.DefaultName)
			.Validate(
				static options => options.MaximumConnections > 0
					&& options.MaximumConnectionsPerIdentity > 0
					&& options.MaximumLeasesPerConnection > 0,
				"The bounds of a connection pool are greater than zero.")
			.Validate(static options => options.MaximumWaiters >= 0, "The bound on the waiters of a connection pool is not negative.")
			.Validate(
				static options => IsWait(options.IdleTimeout)
					&& IsWait(options.RentTimeout)
					&& (options.ShutdownTimeout == TimeSpan.Zero || IsWait(options.ShutdownTimeout)),
				"The times of a connection pool are infinite, or positive and at most 49 days; only the shutdown time can be zero.")
			.ValidateOnStart();
		builder.RecordFeature(SshPoolFeatureSeams.POOL_OPTIONS, POOL_OPTIONS_KEY, SshFeatureAction.Added, SshFeatureScope.Builder, OWNER);
		services.AddOptions<SshReconnectOptions>(name ?? Options.DefaultName)
			.Validate(
				static options => options.FirstDelay != Timeout.InfiniteTimeSpan
					&& IsWait(options.FirstDelay)
					&& options.MaximumDelay >= options.FirstDelay
					&& IsWait(options.MaximumDelay),
				"The delays of reconnecting are positive and at most 49 days, and the greatest is not under the first.")
			.Validate(
				static options => options.MaximumAttempts is null or > 0 && options.MaximumConcurrentAttempts > 0,
				"The attempts of reconnecting are greater than zero.")
			.ValidateOnStart();
		builder.RecordFeature(SshPoolFeatureSeams.RECONNECT_OPTIONS, RECONNECT_OPTIONS_KEY, SshFeatureAction.Added, SshFeatureScope.Builder, OWNER);
		services.AddOptions<SshKeepaliveOptions>(name ?? Options.DefaultName)
			.Validate(
				static options => options.Interval is not TimeSpan interval || (interval != Timeout.InfiniteTimeSpan && IsWait(interval)),
				"The keepalive interval is positive and at most 49 days, or none.")
			.Validate(static options => options.MaximumMissedReplies > 0, "At least one keepalive can go unanswered.")
			.ValidateOnStart();
		builder.RecordFeature(SshPoolFeatureSeams.KEEPALIVE_OPTIONS, KEEPALIVE_OPTIONS_KEY, SshFeatureAction.Added, SshFeatureScope.Builder, OWNER);

		if (name is null)
		{
			services.AddSingleton(provider => new SshClient(provider, null, setup.Methods(provider, null)));
			services.AddSingleton<ISshClient>(static provider => provider.GetRequiredService<SshClient>());
			services.AddSingleton<ISshCarrierClient>(static provider => provider.GetRequiredService<SshClient>());
			services.AddSingleton<ISshSessionClient, SshSessionClient>();
			services.AddSingleton<ISshConnectionPool>(static provider => new SshConnectionPool(
				provider.GetRequiredService<SshClient>(),
				provider.GetRequiredService<IOptionsMonitor<SshPoolOptions>>().Get(Options.DefaultName),
				provider.GetService<ISshPoolPolicy>(),
				provider.GetRequiredService<IOptionsMonitor<SshReconnectOptions>>().Get(Options.DefaultName),
				provider.GetService<ISshReconnectPolicy>(),
				provider.GetService<TimeProvider>() ?? TimeProvider.System));
		}
		else
		{
			services.AddKeyedSingleton(name, (provider, _) => new SshClient(provider, name, setup.Methods(provider, name)));
			services.AddKeyedSingleton<ISshClient>(name, (provider, _) => provider.GetRequiredKeyedService<SshClient>(name));
			services.AddKeyedSingleton<ISshCarrierClient>(name, (provider, _) => provider.GetRequiredKeyedService<SshClient>(name));
			services.AddKeyedSingleton<ISshSessionClient, SshSessionClient>(name);
			services.AddKeyedSingleton<ISshConnectionPool>(name, (provider, _) => new SshConnectionPool(
				provider.GetRequiredKeyedService<SshClient>(name),
				provider.GetRequiredService<IOptionsMonitor<SshPoolOptions>>().Get(name),
				provider.GetKeyedService<ISshPoolPolicy>(name),
				provider.GetRequiredService<IOptionsMonitor<SshReconnectOptions>>().Get(name),
				provider.GetKeyedService<ISshReconnectPolicy>(name),
				provider.GetService<TimeProvider>() ?? TimeProvider.System));
		}

		return builder;
	}

	private static bool IsWait(TimeSpan time) => time == Timeout.InfiniteTimeSpan || (time > TimeSpan.Zero && time <= _longest);
}
