// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;

using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>From a signed delivery to an acknowledged alert, on a running host and PostgreSQL.</summary>
[Collection(DatabaseCollection.Name)]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The test resumes on the context of the test.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "ServiceHost.SendAsync disposes the request it sends.")]
public sealed partial class EndToEndTests(DatabaseFixture database)
{
	private const string SECRET = "invented-grafana-secret-0123456789abcdef";

	[Fact]
	public async Task ASignedDelivery_PagesALinkThatAcknowledges_AndTheTokenIsWrittenNowhere()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		RecordingEmail email = new();
		using Telemetry telemetry = new();
		await using ServiceHost host = await StartAsync(database, email, telemetry);
		string firing = Deliveries.Grafana("end-to-end");
		DateTimeOffset sentAt = DateTimeOffset.UtcNow;

		Assert.Equal(HttpStatusCode.Accepted, await host.SendAsync(Signed(firing, sentAt)));
		(string To, string Subject, string Body) page = await ServiceHost.WaitForAsync(
			() => Task.FromResult(email.Sent.FirstOrDefault()), static sent => sent.Body is not null);
		Uri link = new(AcknowledgeLink().Match(page.Body).Value);
		string token = link.Segments[^1];
		Assert.Equal("ada@example.test", page.To);
		Assert.EndsWith(": DiskFull", page.Subject, StringComparison.Ordinal);
		Assert.Equal("https://oncall.example.test/opsrotaplus/v1/ack/" + token, link.AbsoluteUri);

		// A scanner that follows the link changes nothing.
		using (HttpResponseMessage shown = await host.Client.GetAsync(new Uri(link.PathAndQuery, UriKind.Relative), cancellationToken))
		{
			Assert.Equal(HttpStatusCode.OK, shown.StatusCode);
		}

		Assert.Equal(AlertStatus.Open, Assert.Single(await host.AlertsAsync()).Status);

		// The address of a calendar feed is a secret too; this one is invented and also mistyped.
		string calendarToken = new string('c', 42) + "A";

		// Ways a link reaches the host that no route matches, or that are answered before any route: none may write the token.
		foreach (Uri other in (Uri[])
			[
				new($"/opsrotaplus/v1/calendar/{calendarToken}.ics", UriKind.Relative),
				new($"/opsrotaplus/v1/calendar/{calendarToken}.ics/more", UriKind.Relative),
				new(link.PathAndQuery + "/more", UriKind.Relative),
				new(link.PathAndQuery.ToUpperInvariant().Replace(token.ToUpperInvariant(), token, StringComparison.Ordinal), UriKind.Relative),
				new("http://localhost" + link.PathAndQuery),
			])
		{
			using HttpResponseMessage ignored = await host.Client.GetAsync(other, cancellationToken);
		}

		using (HttpResponseMessage posted = await host.Client.PostAsync(new Uri(link.PathAndQuery, UriKind.Relative), content: null, cancellationToken))
		{
			Assert.Equal(HttpStatusCode.OK, posted.StatusCode);
		}

		Alert acknowledged = Assert.Single(await host.AlertsAsync());
		Assert.Equal(AlertStatus.Acknowledged, acknowledged.Status);
		Assert.Equal(host.UserId, acknowledged.AcknowledgedBy?.UserId);

		// The same delivery again, then the same group reported again with a new signature: one alert, one escalation.
		Assert.Equal(HttpStatusCode.OK, await host.SendAsync(Signed(firing, sentAt)));
		Assert.Equal(HttpStatusCode.Accepted, await host.SendAsync(Signed(firing, sentAt.AddSeconds(1))));
		_ = await ServiceHost.WaitForAsync(
			() => host.RunsAsync("OpsRotaPlus/IntakeAlert"), static runs => runs.Count == 2 && runs.All(static run => run.Status == GoldBull.Workflow.WorkflowStatus.Completed));
		Assert.Single(await host.AlertsAsync());
		Assert.Single(await host.RunsAsync("OpsRotaPlus/Escalate"));

		Assert.Equal(HttpStatusCode.Accepted, await host.SendAsync(Signed(Deliveries.Grafana("end-to-end", "resolved"), DateTimeOffset.UtcNow)));
		_ = await ServiceHost.WaitForAsync(host.AlertsAsync, static alerts => alerts.Count == 1 && alerts[0].Status == AlertStatus.Resolved);
		Assert.Single(email.Sent);

		// The capture saw the requests and the work of the host, so that not finding the token says something.
		Assert.Contains(telemetry.Lines, static line => line.Contains("OpsRotaPlus", StringComparison.Ordinal));
		Assert.Contains(telemetry.Lines, static line => line.StartsWith("activity Microsoft.AspNetCore", StringComparison.Ordinal));
		Assert.DoesNotContain(telemetry.Lines, line => line.Contains(token, StringComparison.OrdinalIgnoreCase));
		Assert.DoesNotContain(telemetry.Lines, line => line.Contains(calendarToken, StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public async Task ADeliveryThatCannotBeApplied_PagesSomebody()
	{
		// The sender has its answer and will not send again, so the failure alert is the only way anybody learns of it.
		RecordingEmail email = new();
		using Telemetry telemetry = new();
		await using ServiceHost host = await StartAsync(database, email, telemetry);

		Assert.Equal(HttpStatusCode.Accepted, await host.SendAsync(Signed("""{ "version": "unreadable" }""", DateTimeOffset.UtcNow)));

		(string To, string Subject, string Body) page = await ServiceHost.WaitForAsync(
			() => Task.FromResult(email.Sent.FirstOrDefault()), static sent => sent.Body is not null);
		Assert.Equal("ada@example.test", page.To);
		Assert.StartsWith("intake:grafana:unreadable:", Assert.Single(await host.AlertsAsync()).DedupKey, StringComparison.Ordinal);
	}

	// PostgreSQL refuses an alert of a group that does not exist, and retrying that would hold the page back for minutes.
	[Theory]
	[InlineData("rule")]
	[InlineData("default group")]
	public async Task AnAssignmentGroupThatDoesNotExist_PagesAtOnce_AfterTheRoutableAlertIsOpened(string setting)
	{
		RecordingEmail email = new();
		await using ServiceHost host = await ServiceHost.StartAsync(database, services: services => services.AddSingleton<IOpsRotaPlusEmailNotificationService>(email));
		AlertSourceOptions source = host.Services.GetRequiredService<IOptions<OpsRotaPlusIntakeOptions>>().Value.Sources["alertmanager"];
		source.GroupBy = AlertGrouping.Alert;
		bool byRule = setting == "rule";
		source.Rules.Add(new AlertRoutingRule
		{
			Condition = byRule ? """{"==":[{"var":"labels.team"},"web"]}""" : """{"==":[{"var":"labels.team"},"db"]}""",
			AssignmentGroupId = byRule ? Guid.NewGuid() : host.AssignmentGroupId,
		});
		source.DefaultAssignmentGroup = byRule ? host.AssignmentGroupId : Guid.NewGuid();

		// The alert that cannot be routed comes first, so the other one has to be opened past it.
		const string body = """
			{
				"version": "4", "groupKey": "unknown-group", "status": "firing", "alerts": [
					{ "status": "firing", "labels": { "team": "web" }, "startsAt": "2026-03-01T10:00:00Z", "fingerprint": "2222222222222222" },
					{ "status": "firing", "labels": { "team": "db" }, "startsAt": "2026-03-01T10:00:00Z", "fingerprint": "3333333333333333" }
				]
			}
			""";

		Assert.Equal(HttpStatusCode.Accepted, await host.SendAsync(Deliveries.Bearer("alertmanager", body, ServerFactory.HOOK_TOKEN)));

		// Well under the minutes the retries of a failing store would take.
		_ = await ServiceHost.WaitForAsync(
			() => host.RunsAsync("OpsRotaPlus/IntakeAlert"), static runs => runs.Count == 1 && runs[0].Status == GoldBull.Workflow.WorkflowStatus.Failed);
		IReadOnlyList<Alert> alerts = await host.AlertsAsync();
		Assert.Equal(2, alerts.Count);
		Assert.Single(alerts, static alert => alert.DedupKey.StartsWith("alert:", StringComparison.Ordinal));
		Assert.Single(alerts, static alert => alert.DedupKey.StartsWith("intake:alertmanager:unroutable:", StringComparison.Ordinal));
		_ = await ServiceHost.WaitForAsync(
			() => Task.FromResult(email.Sent.ToList()),
			static sent => sent.Any(static page => page.Subject.Contains("intake:alertmanager:unroutable", StringComparison.Ordinal)));
	}

	private static HttpRequestMessage Signed(string body, DateTimeOffset at) =>
		Deliveries.Signed("grafana", body, SECRET, "X-Grafana-Alerting-Signature", "X-Grafana-Alerting-Timestamp", ':', at);

	// A Grafana hook with a signed timestamp, a recording service in place of the adapter, and every log level open: what the
	// host holds back, it must hold back whatever the settings ask for.
	private static Task<ServiceHost> StartAsync(DatabaseFixture database, RecordingEmail email, Telemetry telemetry) => ServiceHost.StartAsync(
		database,
		static settings =>
		{
			settings["TestSecrets:GrafanaSecret"] = SECRET;
			settings["WorkflowApi:Webhooks:grafana:Scheme"] = "HmacHeader";
			settings["WorkflowApi:Webhooks:grafana:Secret"] = "secret:config:TestSecrets:GrafanaSecret";
			settings["WorkflowApi:Webhooks:grafana:Hmac:Header"] = "X-Grafana-Alerting-Signature";
			settings["WorkflowApi:Webhooks:grafana:Hmac:TimestampHeader"] = "X-Grafana-Alerting-Timestamp";
			settings["WorkflowApi:Webhooks:grafana:Hmac:SignedContent"] = "{timestamp}:{body}";
			settings["OpsRotaPlus:Intake:Sources:grafana:Format"] = "Grafana";
			settings["OpsRotaPlus:Intake:Sources:grafana:DefaultAssignmentGroup"] = ServerFactory.ASSIGNMENT_GROUP;
			settings["https_port"] = "443";
			settings["Logging:LogLevel:Default"] = "Trace";
			settings["Logging:LogLevel:Microsoft.AspNetCore"] = "Trace";
			settings["Logging:LogLevel:Microsoft.AspNetCore.Routing.Matching"] = "Trace";
			settings["Logging:Capture:LogLevel:Default"] = "Trace";
			settings["Logging:Capture:LogLevel:Microsoft.AspNetCore.Hosting.Diagnostics"] = "Trace";
		},
		services => services
			.AddSingleton<IOpsRotaPlusEmailNotificationService>(email)
			.AddSingleton<ILoggerProvider>(telemetry)
			.AddSingleton<IStartupFilter, PathTagging>());

	// As a tracing instrumentation does at the start of a request, before any middleware of the host.
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
	private sealed class PathTagging : IStartupFilter
	{
		public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
		{
			app.Use(static (context, rest) =>
			{
				Activity.Current?.SetTag("url.path", context.Request.Path.Value);
				return rest(context);
			});
			next(app);
		};
	}

	[GeneratedRegex(@"https://\S+/opsrotaplus/v1/ack/[A-Za-z0-9_-]+")]
	private static partial Regex AcknowledgeLink();
}
