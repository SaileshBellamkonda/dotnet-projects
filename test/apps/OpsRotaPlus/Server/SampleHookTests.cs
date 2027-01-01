// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>
/// The sample hooks of <c>appsettings.Sample.json</c>, the file as it ships: each sender as it sends, with invented secrets in
/// the environment variables the file names.
/// </summary>
[Collection(DatabaseCollection.Name)]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The test resumes on the context of the test.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "ServiceHost.SendAsync disposes the request it sends.")]
public sealed class SampleHookTests(DatabaseFixture database)
{
	private const string ALERTMANAGER_TOKEN = "invented-sample-alertmanager-token-0123456789";

	private const string GRAFANA_SECRET = "invented-sample-grafana-secret-0123456789";

	private const string GENERIC_SECRET = "invented-sample-generic-secret-0123456789";

	[Fact]
	public async Task EachSampleHook_OpensAnAlert()
	{
		Environment.SetEnvironmentVariable("OPSROTAPLUS_ALERTMANAGER_TOKEN", ALERTMANAGER_TOKEN);
		Environment.SetEnvironmentVariable("OPSROTAPLUS_GRAFANA_SECRET", GRAFANA_SECRET);
		Environment.SetEnvironmentVariable("OPSROTAPLUS_GENERIC_SECRET", GENERIC_SECRET);
		Environment.SetEnvironmentVariable("OPSROTAPLUS_SMTP_PASSWORD", "invented-sample-smtp-password");
		Environment.SetEnvironmentVariable("OPSROTAPLUS_CLIENT_SECRET", "invented-sample-client-secret");

		// Only what a test cannot take from the file: its database. The baseline hook of the tests goes, so that the file's hooks stand.
		await using ServiceHost host = await ServiceHost.StartAsync(
			database,
			static settings =>
			{
				string connectionString = settings["ConnectionStrings:OpsRotaPlus"]!;
				settings.Clear();
				settings["ConnectionStrings:OpsRotaPlus"] = connectionString;
			},
			// No mail leaves a test.
			static services => services.AddSingleton<IOpsRotaPlusEmailNotificationService>(new RecordingEmail()),
			"Sample");

		HttpStatusCode alertmanager = await host.SendAsync(Deliveries.Bearer("alertmanager", Deliveries.Alertmanager("sample-am"), ALERTMANAGER_TOKEN));
		HttpStatusCode grafana = await host.SendAsync(Deliveries.Signed(
			"grafana", Deliveries.Grafana("sample-grafana"), GRAFANA_SECRET, "X-Grafana-Alerting-Signature", "X-Grafana-Alerting-Timestamp", ':'));
		HttpStatusCode generic = await host.SendAsync(Deliveries.Signed(
			"generic", Deliveries.Generic("sample-generic"), GENERIC_SECRET, "X-Signature", "X-Timestamp", '.'));

		Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.Accepted), (alertmanager, grafana, generic));
		IReadOnlyList<Alert> alerts = await ServiceHost.WaitForAsync(host.AlertsAsync, static list => list.Count == 3);
		Assert.All(alerts, alert => Assert.Equal(host.AssignmentGroupId, alert.AssignmentGroupId));
	}
}
