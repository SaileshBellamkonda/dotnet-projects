// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>Registers the workflow data source of the dashboards.</summary>
public static partial class WorkflowDashboardsServiceCollectionExtensions
{
	/// <summary>Offers workflow data to dashboards. Call <c>AddWorkflowUi</c> as well, which registers the API client.</summary>
	/// <param name="services">The services to add to.</param>
	/// <returns>The same services for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The source is scoped, one per user, and reads with the <see cref="IWorkflowApiClient"/> of that scope. Rows link to
	/// the workflow screens when those are registered.
	/// </remarks>
	public static IServiceCollection AddWorkflowDashboards(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddSingleton(TimeProvider.System);
		services.TryAddEnumerable(ServiceDescriptor.Scoped<IDataSource, WorkflowDataSource>());
		return services;
	}
}
