// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Cli.Internal;

/// <summary>
/// Implements <see cref="IHostCommandApplicationBuilder"/> and <see cref="ITypeRegistrar"/> on top of
/// <see cref="HostApplicationBuilder"/>, bridging the .NET generic host with Spectre.Console's DI model.
/// </summary>
/// <remarks>
/// <para>
/// Constructed by <see cref="HostCommandApp.CreateApplicationBuilder"/> and
/// <see cref="HostCommandApp.CreateEmptyApplicationBuilder"/>. Services registered through
/// <see cref="ITypeRegistrar"/> members are forwarded to the underlying <see cref="IServiceCollection"/>
/// as singleton registrations, satisfying Spectre.Console's type-registration requirements.
/// </para>
/// </remarks>
/// <param name="args">Command-line arguments forwarded to the Spectre.Console command runner.</param>
/// <param name="empty">When <see langword="true"/>, creates an empty host; otherwise uses <see cref="Host.CreateApplicationBuilder()"/>.</param>
internal sealed class HostCommandApplicationBuilder(string[] args, bool empty = false) : IHostCommandApplicationBuilder, ITypeRegistrar
{
	/// <summary>The underlying application builder delegated to for all host-level configuration.</summary>
	private readonly HostApplicationBuilder _hostBuilder = empty ? Host.CreateEmptyApplicationBuilder(null) : Host.CreateApplicationBuilder();
	/// <summary>Gets or sets the Spectre.Console command configurator delegate supplied via <see cref="Configure"/>.</summary>
	internal Action<IConfigurator>? ConfigureCommandConfigurator { get; private set; }

	/// <summary>Gets the command-line arguments forwarded to the Spectre.Console command runner.</summary>
	internal IEnumerable<string> Args { get; } = args;

	/// <summary>Gets the host's property bag, forwarded from the underlying <see cref="HostApplicationBuilder"/>.</summary>
	IDictionary<object, object> IHostApplicationBuilder.Properties => ((IHostApplicationBuilder)_hostBuilder).Properties;

	/// <summary>Gets the configuration manager for the hosted application.</summary>
	public IConfigurationManager Configuration => _hostBuilder.Configuration;

	/// <summary>Gets the host environment information (application name, environment name, content root path).</summary>
	public IHostEnvironment Environment => _hostBuilder.Environment;

	/// <summary>Gets the logging builder used to configure application logging.</summary>
	public ILoggingBuilder Logging => _hostBuilder.Logging;

	/// <summary>Gets the metrics builder used to configure application metrics.</summary>
	public IMetricsBuilder Metrics => _hostBuilder.Metrics;

	/// <summary>Gets the service collection used to register application dependencies.</summary>
	public IServiceCollection Services => _hostBuilder.Services;

	/// <inheritdoc cref="IHostCommandApplicationBuilder.Build"/>
	public IHostCommandApp Build() => new InternalHostCommandApp(this);

	/// <inheritdoc cref="IHostCommandApplicationBuilder.Configure"/>
	public void Configure(Action<IConfigurator> configuration) => ConfigureCommandConfigurator = configuration;

	/// <summary>
	/// Configures a custom service provider factory for the underlying host builder.
	/// </summary>
	/// <typeparam name="TContainerBuilder">The type of the container builder produced by <paramref name="factory"/>.</typeparam>
	/// <param name="factory">The service provider factory to use.</param>
	/// <param name="configure">An optional delegate to further configure the container builder.</param>
	public void ConfigureContainer<TContainerBuilder>(IServiceProviderFactory<TContainerBuilder> factory, Action<TContainerBuilder>? configure = null) where TContainerBuilder : notnull
		=> _hostBuilder.ConfigureContainer(factory, configure);

	/// <summary>
	/// Registers a service type mapped to an implementation type as a singleton in the DI container.
	/// </summary>
	/// <param name="service">The service type to register.</param>
	/// <param name="implementation">The implementation type. Must implement <paramref name="service"/> and have at least one public constructor.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="service"/> or <paramref name="implementation"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when <paramref name="implementation"/> does not implement <paramref name="service"/>, or has no public constructors.</exception>
	public void Register(Type service, Type implementation)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(implementation);

		if (!service.IsAssignableFrom(implementation))
		{
			throw new InvalidOperationException($"The implementation type '{implementation.FullName}' does not implement the service type '{service.FullName}'.");
		}
		if (implementation.GetConstructors().Length == 0)
		{
			throw new InvalidOperationException($"The implementation type '{implementation.FullName}' must have at least one public constructor.");
		}
		Services.AddSingleton(service, implementation);
	}

	/// <summary>
	/// Registers an existing object instance as a singleton for the specified service type.
	/// </summary>
	/// <param name="service">The service type to register.</param>
	/// <param name="implementation">The pre-created instance to register. Must be assignable to <paramref name="service"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="service"/> or <paramref name="implementation"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when <paramref name="implementation"/> is not assignable to <paramref name="service"/>.</exception>
	public void RegisterInstance(Type service, object implementation)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(implementation);

		if (!service.IsInstanceOfType(implementation))
		{
			throw new InvalidOperationException($"The implementation instance of type '{implementation.GetType().FullName}' is not assignable to the service type '{service.FullName}'.");
		}
		Services.AddSingleton(service, implementation);
	}

	/// <summary>
	/// Registers a factory delegate that lazily creates a singleton instance for the specified service type.
	/// </summary>
	/// <param name="service">The service type to register.</param>
	/// <param name="factory">A factory delegate invoked once to produce the singleton instance. Must return an object assignable to <paramref name="service"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="service"/> or <paramref name="factory"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown at resolution time when the factory returns an object not assignable to <paramref name="service"/>.</exception>
	public void RegisterLazy(Type service, Func<object> factory)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(factory);

		Services.AddSingleton(service, _ =>
		{
			object implementation = factory();
			if (!service.IsInstanceOfType(implementation))
			{
				throw new InvalidOperationException($"The implementation instance of type '{implementation.GetType().FullName}' returned by the factory is not assignable to the service type '{service.FullName}'.");
			}
			return implementation;
		});
	}

	/// <summary>Builds the host and wraps it in a <see cref="HostTypeResolver"/> for Spectre.Console.</summary>
	/// <returns>A new <see cref="ITypeResolver"/> backed by the built host's service provider.</returns>
	ITypeResolver ITypeRegistrar.Build() => new HostTypeResolver(_hostBuilder.Build());
}
