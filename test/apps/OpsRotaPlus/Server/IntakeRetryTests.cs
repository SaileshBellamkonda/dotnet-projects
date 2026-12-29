// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Workflow;

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>A step of the intake that fails part way and is run again, on a running host and PostgreSQL.</summary>
[Collection(DatabaseCollection.Name)]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The test resumes on the context of the test.")]
public sealed class IntakeRetryTests(DatabaseFixture database)
{
	private const string LATER = "2026-03-01T11:00:00Z";

	[Fact]
	public async Task AResolveRunAgain_OpensTheFiringThatArrivedBeforeItFailed()
	{
		ResolveFault fault = new();
		await using ServiceHost host = await ServiceHost.StartAsync(database, services: fault.AddTo);
		IOpsRotaPlusIntakeSteps steps = host.Services.GetRequiredService<IOpsRotaPlusIntakeSteps>();
		await ApplyAsync(steps, await ParseAsync(steps, Deliveries.Alertmanager("retry")));
		ApplyAlertRequestV1 resolve = await ParseAsync(steps, Deliveries.Alertmanager("retry", "resolved"));
		fault.AfterNextUpdate = async () =>
		{
			await ApplyAsync(steps, await ParseAsync(steps, Deliveries.Alertmanager("retry", startsAt: LATER)));
			fault.FailNextResolvedRead = true;
		};

		await Assert.ThrowsAnyAsync<Exception>(() => ApplyAsync(steps, resolve));
		Alert resolved = Assert.Single(await host.AlertsAsync());
		ApplyAlertResultV1 again = await ApplyAsync(steps, resolve);

		Assert.Equal(AlertStatus.Resolved, resolved.Status);
		Assert.Equal(1, again.Opened);
		Alert open = Assert.Single(await host.AlertsAsync(), alert => alert.Status != AlertStatus.Resolved);
		Assert.Equal("firing", Assert.Single(open.Data["members"]!.AsArray())!["status"]!.GetValue<string>());
	}

	private static async Task<ApplyAlertRequestV1> ParseAsync(IOpsRotaPlusIntakeSteps steps, string body)
	{
		ParseAlertResultV1 parsed = await steps
			.ParseAlertAsync(new ParseAlertRequestV1("alertmanager", JsonNode.Parse(body)), TestContext.Current.CancellationToken)
			.ConfigureAwait(false);
		return new ApplyAlertRequestV1("alertmanager", parsed.Routes);
	}

	private static Task<ApplyAlertResultV1> ApplyAsync(IOpsRotaPlusIntakeSteps steps, ApplyAlertRequestV1 request)
		=> steps.ApplyAlertAsync(request, TestContext.Current.CancellationToken);

	/// <summary>The intake store of the host, with one delivery applied in the middle of another and one read that fails.</summary>
	private sealed class ResolveFault : IOpsRotaPlusAlertIntakeStore
	{
		private IOpsRotaPlusAlertIntakeStore? _store;

		public Func<Task>? AfterNextUpdate { get; set; }

		public bool FailNextResolvedRead { get; set; }

		public void AddTo(IServiceCollection services)
		{
			ServiceDescriptor inner = services.Single(service => service.ServiceType == typeof(IOpsRotaPlusAlertIntakeStore));
			services.Replace(ServiceDescriptor.Singleton<IOpsRotaPlusAlertIntakeStore>(provider =>
			{
				_store = (IOpsRotaPlusAlertIntakeStore)inner.ImplementationFactory!(provider);
				return this;
			}));
		}

		public Task<Alert?> FindOpenAsync(string dedupKey, CancellationToken cancellationToken = default)
			=> _store!.FindOpenAsync(dedupKey, cancellationToken);

		public Task<Alert?> FindLastResolvedAsync(string dedupKey, CancellationToken cancellationToken = default)
		{
			if (FailNextResolvedRead)
			{
				FailNextResolvedRead = false;
				throw new InvalidOperationException("The connection was lost.");
			}

			return _store!.FindLastResolvedAsync(dedupKey, cancellationToken);
		}

		public async Task<bool> UpdateDataAsync(Guid alertId, JsonNode expectedData, JsonNode data, CancellationToken cancellationToken = default)
		{
			bool updated = await _store!.UpdateDataAsync(alertId, expectedData, data, cancellationToken).ConfigureAwait(false);
			if (AfterNextUpdate is { } next)
			{
				AfterNextUpdate = null;
				await next().ConfigureAwait(false);
			}

			return updated;
		}
	}
}
