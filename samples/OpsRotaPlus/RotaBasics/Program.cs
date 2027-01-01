// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.OpsRotaPlus.Samples.Database;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.OpsRotaPlus.RotaBasics;

/// <summary>The entry point.</summary>
internal static class Program
{
	private static async Task<int> Main(string[] args)
	{
		using CancellationTokenSource stop = new();
		Console.CancelKeyPress += (_, pressed) =>
		{
			// The run ends by itself, which removes the container.
			pressed.Cancel = true;
			stop.Cancel();
		};

		try
		{
			await RunAsync(args, Console.Out, stop.Token).ConfigureAwait(false);
			return 0;
		}
		catch (SampleStartupException exception)
		{
			await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			return 1;
		}
	}

	/// <summary>Opens the database, runs the scenario and closes the database again.</summary>
	/// <param name="args">The command line, which wins over the environment variables.</param>
	/// <param name="output">Where the sample tells what it does.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what was found.</returns>
	internal static async Task<RotaBasicsReport> RunAsync(string[] args, TextWriter output, CancellationToken cancellationToken = default)
	{
		IConfiguration configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();

		SampleDatabase database = await SampleDatabase.OpenAsync(
			configuration[SampleDatabase.ConnectionStringKey], [SampleSchema.Core, SampleSchema.OpsRotaPlus], cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable databaseLifetime = database.ConfigureAwait(false);

		ServiceCollection services = new();
		services.AddLogging();
		services.AddNpgsqlDataSource(database.ConnectionString);
		services.AddOpsRotaPlusPostgreSQL();

		ServiceProvider provider = services.BuildServiceProvider();
		await using ConfiguredAsyncDisposable providerLifetime = provider.ConfigureAwait(false);
		AsyncServiceScope scope = provider.CreateAsyncScope();
		await using ConfiguredAsyncDisposable scopeLifetime = scope.ConfigureAwait(false);

		return await RotaScenario.RunAsync(
			scope.ServiceProvider.GetRequiredService<IOpsRotaPlusDataOperations>(),
			scope.ServiceProvider.GetRequiredService<IOpsRotaPlusOverrideStore>(),
			output,
			DateTime.UtcNow,
			cancellationToken).ConfigureAwait(false);
	}
}
