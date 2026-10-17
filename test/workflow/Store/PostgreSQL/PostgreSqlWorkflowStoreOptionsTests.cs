// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves the registration refuses options the store cannot run with, naming the property, when the store is resolved.
/// </summary>
/// <remarks>Nothing connects: resolving the store opens no connection.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PostgreSqlWorkflowStoreOptionsTests
{
	/// <summary>Gets each invalid setting with the property its failure must name.</summary>
	/// <value>The property name and the setting that breaks it.</value>
	public static TheoryData<string, string> InvalidSettings => new()
	{
		{ nameof(PostgreSqlWorkflowStoreOptions.HubName), "blank" },
		{ nameof(PostgreSqlWorkflowStoreOptions.HubName), "unset" },
		{ nameof(PostgreSqlWorkflowStoreOptions.LeaseDuration), "zero" },
		{ nameof(PostgreSqlWorkflowStoreOptions.LeaseDuration), "negative" },
		{ nameof(PostgreSqlWorkflowStoreOptions.PartitionMonthsBack), "negative" },
		{ nameof(PostgreSqlWorkflowStoreOptions.PartitionMonthsAhead), "negative" },
		{ nameof(PostgreSqlWorkflowStoreOptions.PartitionRetention), "zero" },
		{ nameof(PostgreSqlWorkflowStoreOptions.WorkerRetention), "zero" },
		{ nameof(PostgreSqlWorkflowStoreOptions.PartitionPurgeBatchSize), "zero" },
	};

	/// <summary>Verifies that each invalid option fails the resolution with a message naming it, keyed or not.</summary>
	/// <param name="property">The property the message must name.</param>
	/// <param name="setting">Which invalid value to set.</param>
	[Theory]
	[MemberData(nameof(InvalidSettings))]
	public async Task AnInvalidOption_FailsAtResolution_NamingTheProperty(string property, string setting)
	{
		foreach (string? serviceKey in (string?[])[null, "keyed"])
		{
			ServiceProvider provider = Build(options => Break(options, property, setting), serviceKey);
			await using (provider.ConfigureAwait(true))
			{
				InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => Resolve(provider, serviceKey));

				Assert.Contains($"{nameof(PostgreSqlWorkflowStoreOptions)}.{property}", thrown.Message, StringComparison.Ordinal);
			}
		}
	}

	/// <summary>Verifies that the values that mean something are accepted: no claim bound, and no partitions around the current month.</summary>
	/// <param name="maxMessagesPerClaim">The claim bound.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public async Task NoClaimBoundAndNoExtraPartitions_AreAccepted(int maxMessagesPerClaim)
	{
		ServiceProvider provider = Build(options =>
		{
			options.HubName = "default";
			options.MaxMessagesPerClaim = maxMessagesPerClaim;
			options.PartitionMonthsBack = 0;
			options.PartitionMonthsAhead = 0;
		});
		await using (provider.ConfigureAwait(true))
		{
			Assert.NotNull(Resolve(provider, serviceKey: null));
		}
	}

	private static ServiceProvider Build(Action<PostgreSqlWorkflowStoreOptions> configure, string? serviceKey = null)
	{
		ServiceCollection services = new();
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		services.AddSingleton(_ => NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=nobody;Password=nothing"));
		services.AddPostgreSqlWorkflowStore(configure, serviceKey);
		return services.BuildServiceProvider();
	}

	private static IWorkflowStore Resolve(ServiceProvider provider, string? serviceKey)
		=> serviceKey is null ? provider.GetRequiredService<IWorkflowStore>() : provider.GetRequiredKeyedService<IWorkflowStore>(serviceKey);

	private static void Break(PostgreSqlWorkflowStoreOptions options, string property, string setting)
	{
		TimeSpan duration = setting == "negative" ? TimeSpan.FromSeconds(-1) : TimeSpan.Zero;
		options.HubName = "default";
		switch (property)
		{
			case nameof(PostgreSqlWorkflowStoreOptions.HubName):
				options.HubName = setting == "unset" ? null! : "  ";
				break;
			case nameof(PostgreSqlWorkflowStoreOptions.LeaseDuration):
				options.LeaseDuration = duration;
				break;
			case nameof(PostgreSqlWorkflowStoreOptions.PartitionMonthsBack):
				options.PartitionMonthsBack = -1;
				break;
			case nameof(PostgreSqlWorkflowStoreOptions.PartitionMonthsAhead):
				options.PartitionMonthsAhead = -1;
				break;
			case nameof(PostgreSqlWorkflowStoreOptions.PartitionRetention):
				options.PartitionRetention = duration;
				break;
			case nameof(PostgreSqlWorkflowStoreOptions.WorkerRetention):
				options.WorkerRetention = duration;
				break;
			default:
				options.PartitionPurgeBatchSize = 0;
				break;
		}
	}
}
