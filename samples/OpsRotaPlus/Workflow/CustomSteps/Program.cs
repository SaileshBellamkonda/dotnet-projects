// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text.Json;

using GoldBull.OpsRotaPlus.Samples.Database;
using GoldBull.Workflow;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using Npgsql;

namespace GoldBull.OpsRotaPlus.Workflow.CustomSteps;

/// <summary>What the three runs of the sample came to.</summary>
/// <param name="Routine">A matter that can wait.</param>
/// <param name="Urgent">A matter that cannot.</param>
/// <param name="Unstaffed">A matter for a group with nobody on shift.</param>
/// <param name="Contacts">What the providers were asked, oldest first.</param>
internal sealed record CustomStepsReport(ReachResult Routine, ReachResult Urgent, ReachResult Unstaffed, IReadOnlyList<Contact> Contacts);

/// <summary>The entry point.</summary>
internal static class Program
{
	private static async Task<int> Main(string[] args)
	{
		using CancellationTokenSource stop = new();
		Console.CancelKeyPress += (_, pressed) =>
		{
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

	/// <summary>Opens the database, starts a worker, runs the workflow three times and stops again.</summary>
	/// <param name="args">The command line.</param>
	/// <param name="output">Where the sample tells what happened.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what the runs came to.</returns>
	internal static async Task<CustomStepsReport> RunAsync(string[] args, TextWriter output, CancellationToken cancellationToken = default)
	{
		HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
		builder.Logging.SetMinimumLevel(LogLevel.Warning);

		SampleDatabase database = await SampleDatabase.OpenAsync(
			builder.Configuration[SampleDatabase.ConnectionStringKey],
			[SampleSchema.Core, SampleSchema.OpsRotaPlus, SampleSchema.Workflow],
			cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable databaseLifetime = database.ConfigureAwait(false);

		IServiceCollection services = builder.Services;
		services.AddNpgsqlDataSource(database.ConnectionString);
		services.AddOpsRotaPlusPostgreSQL();

		StandInChannels channels = new(output);
		services.AddSingleton<IOpsRotaPlusEmailNotificationService>(channels);
		services.AddSingleton<IOpsRotaPlusSmsNotificationService>(channels);
		services.AddSingleton<IOpsRotaPlusPhoneCallNotificationService>(channels);

		services.AddPostgreSqlWorkflowStore(static store => store.HubName = "customsteps");
		services.AddWorkflowClient();
		services.AddWorkflowWorker(static worker => worker
			.AddOpsRotaPlusSteps(static options => options.AllowNoFallbackGroup = true)
			.AddAnnotatedWorkflowsFrom(typeof(ReachSomebodyWorkflow)));

		using IHost host = builder.Build();

		SampleGroups groups;
		AsyncServiceScope scope = host.Services.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			groups = await SampleRota.SeedAsync(scope.ServiceProvider.GetRequiredService<IOpsRotaPlusDataOperations>(), cancellationToken).ConfigureAwait(false);
		}

		await host.StartAsync(cancellationToken).ConfigureAwait(false);
		IWorkflowClient client = host.Services.GetRequiredService<IWorkflowClient>();

		ReachResult routine = await ReachAsync(
			new ReachRequest(groups.Staffed, "Certificate expires next month", "Renew the certificate of the mail server.", Urgent: false)).ConfigureAwait(false);
		ReachResult urgent = await ReachAsync(
			new ReachRequest(groups.Staffed, "Payments are failing", "The payment service answers errors.", Urgent: true)).ConfigureAwait(false);
		ReachResult unstaffed = await ReachAsync(
			new ReachRequest(groups.Unstaffed, "Payments are failing", "The payment service answers errors.", Urgent: true)).ConfigureAwait(false);

		await host.StopAsync(cancellationToken).ConfigureAwait(false);
		return new CustomStepsReport(routine, urgent, unstaffed, channels.Contacts);

		async Task<ReachResult> ReachAsync(ReachRequest request)
		{
			WorkflowInstanceId run = await client.StartWorkflowAsync(ReachSomebodyWorkflow.NAME, "V1", request, cancellationToken).ConfigureAwait(false);
			WorkflowSnapshot? finished = await client.WaitForCompletionAsync(run.InstanceId, run.ExecutionId, TimeSpan.FromMinutes(1), cancellationToken).ConfigureAwait(false);
			if (finished is not { Status: WorkflowStatus.Completed, Output: { } json })
			{
				throw new InvalidOperationException($"The run did not complete: {finished?.Status} {finished?.FailureDetails?.ErrorMessage}");
			}

			ReachResult result = JsonSerializer.Deserialize<ReachResult>(json, JsonSerializerOptions.Web)!;
			await output.WriteLineAsync($"{request.Subject}: {result.Channel}, {result.Tried.Count} tried.").ConfigureAwait(false);
			return result;
		}
	}
}
