// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Cli;

/// <summary>
/// Extends <see cref="IHostApplicationBuilder"/> with Spectre.Console command configuration and builds an <see cref="IHostCommandApp"/>.
/// </summary>
/// <remarks>
/// <para>
/// Obtain an instance via <see cref="HostCommandApp.CreateApplicationBuilder"/> or
/// <see cref="HostCommandApp.CreateEmptyApplicationBuilder"/>. After configuring services and
/// commands, call <see cref="Build"/> to produce the runnable <see cref="IHostCommandApp"/>.
/// </para>
/// <para>
/// The host that this builder configures is built to resolve services and is never started: a registered
/// <see cref="IHostedService"/> does not run.
/// </para>
/// </remarks>
/// <seealso cref="IHostCommandApp"/>
public interface IHostCommandApplicationBuilder : IHostApplicationBuilder
{
	/// <summary>
	/// Configures the Spectre.Console command tree using the supplied <see cref="IConfigurator"/> delegate.
	/// </summary>
	/// <param name="configuration">A delegate that receives the <see cref="IConfigurator"/> and registers commands, settings, and application metadata.</param>
	void Configure(Action<IConfigurator> configuration);

	/// <summary>
	/// Builds and returns an <see cref="IHostCommandApp"/> using the current builder configuration.
	/// </summary>
	/// <returns>A fully configured <see cref="IHostCommandApp"/> ready to execute via <see cref="IHostCommandApp.RunAsync"/>.</returns>
	IHostCommandApp Build();
}
