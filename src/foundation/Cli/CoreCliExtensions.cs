// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Cli;

/// <summary>
/// Provides internal extension methods for configuring Spectre.Console and host command application services.
/// </summary>
/// <remarks>
/// <para>
/// These extensions wire up the Spectre.Console <see cref="IAnsiConsole"/> singleton into the DI container and
/// integrate it with the <see cref="IHostCommandApplicationBuilder"/> pipeline.
/// </para>
/// </remarks>
internal static class CoreCliExtensions
{
	/// <summary>
	/// Registers a configured <see cref="IAnsiConsole"/> singleton that uses auto-detected ANSI and color support.
	/// </summary>
	/// <param name="serviceCollection">The <see cref="IServiceCollection"/> to register with. Must not be <see langword="null"/>.</param>
	/// <returns>The same <see cref="IServiceCollection"/> for fluent chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="serviceCollection"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddAnsiConsole(this IServiceCollection serviceCollection)
	{
		ArgumentNullException.ThrowIfNull(serviceCollection);

		serviceCollection.AddSingleton(_ => AnsiConsole.Create(new()
		{
			Ansi = AnsiSupport.Detect,
			ColorSystem = ColorSystemSupport.Detect,
			Out = new AnsiConsoleOutput(Console.Out)
		}));

		return serviceCollection;
	}

	/// <summary>
	/// Configures the <see cref="IHostCommandApplicationBuilder"/> by registering <see cref="IAnsiConsole"/> in its service collection.
	/// </summary>
	/// <param name="hostCommandAppBuilder">The <see cref="IHostCommandApplicationBuilder"/> to configure. Must not be <see langword="null"/>.</param>
	/// <returns>The same <see cref="IHostCommandApplicationBuilder"/> for fluent chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="hostCommandAppBuilder"/> is <see langword="null"/>.</exception>
	public static IHostCommandApplicationBuilder ConfigureHostCommandApplicationBuilder(this IHostCommandApplicationBuilder hostCommandAppBuilder)
	{
		ArgumentNullException.ThrowIfNull(hostCommandAppBuilder);
		hostCommandAppBuilder.Services.AddAnsiConsole();
		return hostCommandAppBuilder;
	}
}
