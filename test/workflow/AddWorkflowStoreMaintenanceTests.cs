// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="WorkflowServiceCollectionExtensions.AddWorkflowStoreMaintenance"/> refuses options that would fail
/// inside the background loop or purge instances that are still running, and registers one loop per store.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AddWorkflowStoreMaintenanceTests
{
	[Fact]
	public void AddWorkflowStoreMaintenance_WithTheDefaults_RegistersOneHostedService()
	{
		ServiceCollection services = new();

		_ = services.AddWorkflowStoreMaintenance();

		Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IHostedService));
	}

	[Fact]
	public void AddWorkflowStoreMaintenance_CalledTwiceForTheSameStore_RegistersOneHostedService()
	{
		ServiceCollection services = new();

		_ = services.AddWorkflowStoreMaintenance();
		_ = services.AddWorkflowStoreMaintenance(options => options.TerminalRetention = TimeSpan.FromDays(7));

		Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IHostedService));
	}

	[Fact]
	public void AddWorkflowStoreMaintenance_ForTwoDifferentStores_RegistersOneHostedServiceEach()
	{
		ServiceCollection services = new();

		_ = services.AddWorkflowStoreMaintenance(serviceKey: "orders");
		_ = services.AddWorkflowStoreMaintenance(serviceKey: "billing");
		_ = services.AddWorkflowStoreMaintenance(serviceKey: "orders");

		Assert.Equal(2, services.Count(descriptor => descriptor.ServiceType == typeof(IHostedService)));
	}

	[Fact]
	public void AddWorkflowStoreMaintenance_WithNoPurgeStatuses_Throws()
	{
		ServiceCollection services = new();

		ArgumentException exception = Assert.Throws<ArgumentException>(
			() => services.AddWorkflowStoreMaintenance(options => options.PurgeStatuses = []));

		Assert.Contains("PurgeStatuses", exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(WorkflowStatus.Running)]
	[InlineData(WorkflowStatus.Pending)]
	[InlineData(WorkflowStatus.Suspended)]
	[InlineData(WorkflowStatus.ContinuedAsNew)]
	public void AddWorkflowStoreMaintenance_WithANonTerminalPurgeStatus_Throws(WorkflowStatus status)
	{
		ServiceCollection services = new();

		ArgumentException exception = Assert.Throws<ArgumentException>(
			() => services.AddWorkflowStoreMaintenance(options => options.PurgeStatuses = [WorkflowStatus.Completed, status]));

		Assert.Contains(status.ToString(), exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void AddWorkflowStoreMaintenance_WithANonPositiveInterval_Throws(int seconds)
	{
		ServiceCollection services = new();

		_ = Assert.Throws<ArgumentOutOfRangeException>(
			() => services.AddWorkflowStoreMaintenance(options => options.Interval = TimeSpan.FromSeconds(seconds)));
	}

	[Fact]
	public void AddWorkflowStoreMaintenance_WithAnIntervalBeyondWhatATimerSupports_Throws()
	{
		ServiceCollection services = new();

		_ = Assert.Throws<ArgumentOutOfRangeException>(
			() => services.AddWorkflowStoreMaintenance(options => options.Interval = TimeSpan.FromDays(60)));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	public void AddWorkflowStoreMaintenance_WithANonPositivePurgeBatchSize_Throws(int size)
	{
		ServiceCollection services = new();

		_ = Assert.Throws<ArgumentOutOfRangeException>(
			() => services.AddWorkflowStoreMaintenance(options => options.PurgeBatchSize = size));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	public void AddWorkflowStoreMaintenance_WithANonPositiveBatchCount_Throws(int batches)
	{
		ServiceCollection services = new();

		_ = Assert.Throws<ArgumentOutOfRangeException>(
			() => services.AddWorkflowStoreMaintenance(options => options.MaxPurgeBatchesPerRound = batches));
	}
}
