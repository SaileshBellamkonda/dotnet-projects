// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// Lets the sign-ins of a shell host survive a restart and be shared by several nodes.
/// </summary>
public static partial class UiShellServerSessionExtensions
{
	/// <summary>
	/// Keeps the sign-ins in the <see cref="IDistributedCache"/> of the host, encrypted with its data-protection key ring,
	/// instead of the memory of the process alone.
	/// </summary>
	/// <param name="services">The service collection of the host.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown when the host starts and has registered no <see cref="IDistributedCache"/>, which this call does not do: the host
	/// chooses Redis, SQL Server or another provider.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The call works before or after <c>AddUiShellServer</c>. A host that registered its own
	/// <see cref="Tokens.IUiSessionPersistence"/> first keeps it. Without this call a host keeps every sign-in in memory and
	/// nothing is written to a cache.
	/// </para>
	/// <para>
	/// A cache that lives in the process (<c>AddDistributedMemoryCache</c>) shares nothing between nodes and loses its entries on
	/// a restart; the host logs a warning at start. The sign-in cookie and the anti-forgery token are protected with the
	/// data-protection key ring too, so for more than one node the ring has to be shared as well (<c>PersistKeysTo...</c>).
	/// Two nodes can refresh one sign-in at the same moment; session affinity at the load balancer avoids that.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// builder.Services.AddStackExchangeRedisCache(options => options.Configuration = "cache:6379");
	/// builder.Services.AddUiShellServerDistributedSessions();
	/// </code>
	/// </example>
	public static IServiceCollection AddUiShellServerDistributedSessions(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddDataProtection();
		services.TryAddSingleton(TimeProvider.System);
		services.TryAddSingleton<Tokens.IUiSessionPersistence>(static provider => new Tokens.DistributedCacheUiSessionPersistence(
			provider.GetService<IDistributedCache>()
				?? throw new InvalidOperationException($"{nameof(AddUiShellServerDistributedSessions)} needs an {nameof(IDistributedCache)}, and none is registered: register one, such as the Redis or SQL Server cache."),
			provider.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<ILogger<Tokens.DistributedCacheUiSessionPersistence>>()));
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, SessionPersistenceCheck>());

		return services;
	}

	// Resolves the persistence at start, so that a missing cache stops the host there and not at the first sign-in.
	private sealed partial class SessionPersistenceCheck(IServiceProvider services, ILogger<SessionPersistenceCheck> logger) : IHostedService
	{
		public Task StartAsync(CancellationToken cancellationToken)
		{
			if (services.GetRequiredService<Tokens.IUiSessionPersistence>() is Tokens.DistributedCacheUiSessionPersistence
				&& services.GetService<IDistributedCache>() is MemoryDistributedCache)
			{
				LogPerNodeCache(logger);
			}

			return Task.CompletedTask;
		}

		public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		[LoggerMessage(LogLevel.Warning, "The distributed cache of the sign-ins lives in this process: sign-ins are shared only inside this process and are lost with it. Register a shared IDistributedCache, such as Redis.")]
		private static partial void LogPerNodeCache(ILogger logger);
	}
}
