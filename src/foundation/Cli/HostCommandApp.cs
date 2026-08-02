// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Cli.Internal;

namespace GoldBull.Cli;

/// <summary>
/// Serves as the abstract base class for Spectre.Console CLI applications integrated with the .NET generic host.
/// </summary>
/// <remarks>
/// <para>
/// Subclass <see cref="HostCommandApp"/> and override <see cref="RunAsync"/> to implement custom entry-point
/// logic, or use the static factory methods to obtain a fully configured instance without subclassing:
/// <list type="bullet">
///   <item><see cref="CreateApplicationBuilder"/> — creates a host application builder backed by <see cref="Host.CreateApplicationBuilder()"/>.</item>
///   <item><see cref="CreateEmptyApplicationBuilder"/> — creates an empty application builder backed by <see cref="Host.CreateEmptyApplicationBuilder"/>.</item>
/// </list>
/// </para>
/// <para>
/// All factory methods return a builder that exposes <c>Configure(Action&lt;IConfigurator&gt;)</c> for registering
/// the Spectre.Console command tree. Call <c>Build()</c> on the resulting builder to obtain a runnable
/// <see cref="IHostCommandApp"/>.
/// </para>
/// </remarks>
/// <seealso cref="IHostCommandApp"/>
/// <seealso cref="IHostCommandApplicationBuilder"/>
public abstract class HostCommandApp : IHostCommandApp
{
	/// <inheritdoc/>
	public abstract Task<int> RunAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates an <see cref="IHostCommandApplicationBuilder"/> backed by <see cref="Host.CreateApplicationBuilder()"/>.
	/// </summary>
	/// <param name="args">Command-line arguments passed to the application.</param>
	/// <returns>A new <see cref="IHostCommandApplicationBuilder"/> instance.</returns>
	public static IHostCommandApplicationBuilder CreateApplicationBuilder(string[] args)
		=> new HostCommandApplicationBuilder(args)
			.ConfigureHostCommandApplicationBuilder();

	/// <summary>
	/// Creates an <see cref="IHostCommandApplicationBuilder"/> backed by <see cref="Host.CreateEmptyApplicationBuilder"/>,
	/// with no default middleware or services pre-registered.
	/// </summary>
	/// <param name="args">Command-line arguments passed to the application.</param>
	/// <returns>A new <see cref="IHostCommandApplicationBuilder"/> instance with an empty host configuration.</returns>
	public static IHostCommandApplicationBuilder CreateEmptyApplicationBuilder(string[] args)
		=> new HostCommandApplicationBuilder(args, true)
			.ConfigureHostCommandApplicationBuilder();
}
