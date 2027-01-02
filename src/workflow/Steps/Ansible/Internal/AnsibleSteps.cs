// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Ansible.Internal;

/// <summary>Runs the steps of <see cref="IAnsibleSteps"/>. Each one asks the guard before it opens the connection.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed partial class AnsibleSteps(
	AnsibleController controller, IConnectionSecrets secrets, AnsibleStepOptions options, IMeterFactory? meterFactory = null) : IAnsibleSteps
{
	private const string JOBS = "jobs";
	private const string WORKFLOW_JOBS = "workflow_jobs";

	private static readonly TimeSpan _cancelTimeout = TimeSpan.FromSeconds(30);

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	public static bool IsFinished(string status) => status is "successful" or "failed" or "error" or "canceled";

	public Task<AnsibleLaunchResultV1> LaunchJobV1Async(AnsibleLaunchRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default) =>
		GuardAsync("Ansible/LaunchJob", "step.ansible_launch_job", () => LaunchAsync("Ansible/LaunchJob", context, request, workflow: false, cancellationToken), cancellationToken);

	public Task<AnsibleLaunchResultV1> LaunchWorkflowJobV1Async(AnsibleLaunchRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default) =>
		GuardAsync("Ansible/LaunchWorkflowJob", "step.ansible_launch_workflow_job", () => LaunchAsync("Ansible/LaunchWorkflowJob", context, request, workflow: true, cancellationToken), cancellationToken);

	public Task<AnsibleJobResultV1> GetJobV1Async(AnsibleJobRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Ansible/GetJob", "step.ansible_get_job", () => GetJobAsync(request, context, cancellationToken), cancellationToken);
	}

	private async Task<AnsibleJobResultV1> GetJobAsync(AnsibleJobRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		(AnsibleController.Session session, int template, string status) = await JobAsync(
			"Ansible/GetJob", context, request.Connection, request.JobId, request.IsWorkflowJob, cancellationToken).ConfigureAwait(false);
		return new AnsibleJobResultV1 { JobId = request.JobId, TemplateId = template, Status = session.Redact(status), Finished = IsFinished(status) };
	}

	public Task<AnsibleCancelResultV1> CancelJobV1Async(AnsibleJobRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Ansible/CancelJob", "step.ansible_cancel_job", () => CancelJobAsync(request, context, cancellationToken), cancellationToken);
	}

	private async Task<AnsibleCancelResultV1> CancelJobAsync(AnsibleJobRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		const string STEP = "Ansible/CancelJob";
		(AnsibleController.Session session, _, string status) = await JobAsync(
			STEP, context, request.Connection, request.JobId, request.IsWorkflowJob, cancellationToken).ConfigureAwait(false);
		if (IsFinished(status))
		{
			return new AnsibleCancelResultV1 { Requested = false, Status = session.Redact(status) };
		}

		string collection = request.IsWorkflowJob ? WORKFLOW_JOBS : JOBS;
		(HttpStatusCode code, string body) = await session.SendAsync(HttpMethod.Post, Path(collection, request.JobId, "cancel/"), body: null, cancellationToken)
			.ConfigureAwait(false);
		if ((int)code is >= 200 and < 300)
		{
			return new AnsibleCancelResultV1 { Requested = true, Status = session.Redact(status) };
		}

		// The controller refuses to cancel a job that has ended meanwhile
		if (code == HttpStatusCode.MethodNotAllowed)
		{
			(HttpStatusCode read, string again) = await session.SendAsync(HttpMethod.Get, Path(collection, request.JobId), body: null, cancellationToken)
				.ConfigureAwait(false);
			string now = Text(session.Object(read, again)["status"]) ?? string.Empty;
			if (IsFinished(now))
			{
				return new AnsibleCancelResultV1 { Requested = false, Status = session.Redact(now) };
			}
		}

		throw session.Failure(code, body, final: null);
	}

	public Task<AnsibleOutputResultV1> GetJobOutputV1Async(AnsibleOutputRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Ansible/GetJobOutput", "step.ansible_get_job_output", () => GetJobOutputAsync(request, context, cancellationToken), cancellationToken);
	}

	private async Task<AnsibleOutputResultV1> GetJobOutputAsync(AnsibleOutputRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		(AnsibleController.Session session, _, _) = await JobAsync(
			"Ansible/GetJobOutput", context, request.Connection, request.JobId, workflow: false, cancellationToken).ConfigureAwait(false);
		if (request.OmitOutput)
		{
			return new AnsibleOutputResultV1();
		}

		(string Text, bool Truncated)? tail = await session.TailAsync(
			Path(JOBS, request.JobId, "stdout/?format=txt_download"), options.MaxOutputLength, cancellationToken).ConfigureAwait(false);
		return tail is { } read
			? new AnsibleOutputResultV1 { Output = read.Text.Length == 0 ? null : read.Text, Truncated = read.Truncated }
			: new AnsibleOutputResultV1 { Truncated = true, OutputTooLarge = true };
	}

	private async Task<AnsibleLaunchResultV1> LaunchAsync(
		string step, StepRunContext? context, AnsibleLaunchRequestV1 request, bool workflow, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		AnsibleGuard.Launch(options, step, request, workflow);
		Dictionary<string, string> hidden = await SecretsAsync(step, request.TemplateId, cancellationToken).ConfigureAwait(false);
		AnsibleController.Session session = await controller.OpenAsync(
			step, context?.StepName ?? step, request.Connection, options.ApiPrefix, new AnsibleRedaction(hidden.Values), cancellationToken).ConfigureAwait(false);

		JsonObject variables = [];
		foreach ((string name, JsonElement value) in request.ExtraVariables ?? new Dictionary<string, JsonElement>())
		{
			variables[name] = JsonNode.Parse(value.GetRawText());
		}

		foreach ((string name, string value) in hidden)
		{
			variables[name] = value;
		}

		string template = Path(workflow ? "workflow_job_templates" : "job_templates", request.TemplateId);
		if (!workflow)
		{
			await RequireOneJobAsync(session, template, cancellationToken).ConfigureAwait(false);
		}

		await RequireAcceptedAsync(session, template, request.Limit, [.. variables.Select(static entry => entry.Key)], cancellationToken).ConfigureAwait(false);

		JsonObject launch = [];
		if (request.Limit is not null)
		{
			launch["limit"] = request.Limit;
		}

		if (variables.Count > 0)
		{
			launch["extra_vars"] = variables;
		}

		(HttpStatusCode status, string body) = await session.SendAsync(HttpMethod.Post, template + "launch/", launch, cancellationToken).ConfigureAwait(false);
		if ((int)status is < 200 or >= 300)
		{
			// Whatever the answer, a second launch is not the step's to decide
			throw session.Failure(status, body, final: true);
		}

		JsonObject reply = Reply(session, status, body);

		// A job template that is sliced starts a workflow job, whose id is not one of a job: the run is stopped
		if (!workflow && reply["workflow_job"] is not null)
		{
			int? run = Number(reply["workflow_job"]) ?? Number(reply["id"]);
			throw await StopAsync(session, WORKFLOW_JOBS, run,
				string.Create(CultureInfo.InvariantCulture, $"{step}: the template is sliced and started the workflow job {run}")).ConfigureAwait(false);
		}

		if ((Number(reply[workflow ? "workflow_job" : "job"]) ?? Number(reply["id"])) is not { } id)
		{
			throw AnsibleGuard.Refused($"{step}: the answer names no job; whether one was launched is not known.");
		}

		// The job runs without what was ignored, such as the limit, so it is stopped
		if (reply["ignored_fields"] is JsonObject { Count: > 0 })
		{
			throw await StopAsync(session, workflow ? WORKFLOW_JOBS : JOBS, id,
				string.Create(CultureInfo.InvariantCulture, $"{step}: the controller ignored fields of the launch of job {id}")).ConfigureAwait(false);
		}

		return new AnsibleLaunchResultV1 { JobId = id, Status = session.Redact(Text(reply["status"]) ?? "pending") };
	}

	// Cancels what was launched and should not run, and gives the failure that says so
	private static async Task<StepFailureException> StopAsync(AnsibleController.Session session, string collection, int? id, string why)
	{
		string message = why + "; it has no id to cancel it by.";
		if (id is { } run)
		{
			// Not the step's token: what should not run has to be cancelled also when the step is
			using CancellationTokenSource limit = new(_cancelTimeout);
			try
			{
				(HttpStatusCode cancelled, _) = await session.SendAsync(HttpMethod.Post, Path(collection, run, "cancel/"), body: null, limit.Token)
					.ConfigureAwait(false);
				message = string.Create(CultureInfo.InvariantCulture, $"{why}; the cancel was answered {(int)cancelled}.");
			}
			catch (Exception exception) when (exception is StepFailureException or OperationCanceledException or ConnectionException)
			{
				message = why + "; the cancel could not be sent or was not answered.";
			}
		}

		session.Log(message);
		return AnsibleGuard.Refused(message);
	}

	// Each slice is a job of its own under a workflow job, which the job steps cannot follow and a repeat would start again
	private static async Task RequireOneJobAsync(AnsibleController.Session session, string template, CancellationToken cancellationToken)
	{
		(HttpStatusCode status, string body) = await session.SendAsync(HttpMethod.Get, template, body: null, cancellationToken).ConfigureAwait(false);
		if (Number(session.Object(status, body)["job_slice_count"]) is not { } slices || slices > 1)
		{
			throw AnsibleGuard.Refused($"{session.Step}: the template is sliced, or does not say how many slices it has; launch it through a workflow job template.");
		}
	}

	private static JsonObject Reply(AnsibleController.Session session, HttpStatusCode status, string body)
	{
		try
		{
			return session.Object(status, body);
		}
		catch (StepFailureException exception)
		{
			// Launched or not, it is not sent again
			throw AnsibleGuard.Refused(exception.Message + " Whether a job was launched is not known.");
		}
	}

	// The controller drops what a template does not ask for and launches all the same, so this is asked first
	private static async Task RequireAcceptedAsync(
		AnsibleController.Session session, string template, string? limit, IReadOnlyList<string> variables, CancellationToken cancellationToken)
	{
		(HttpStatusCode status, string body) = await session.SendAsync(HttpMethod.Get, template + "launch/", body: null, cancellationToken).ConfigureAwait(false);
		JsonObject settings = session.Object(status, body);
		if (limit is not null && !Is(settings["ask_limit_on_launch"]))
		{
			throw AnsibleGuard.Refused($"{session.Step}: the template would ignore the limit; enable 'Prompt on launch' for it.");
		}

		if (variables.Count == 0 || Is(settings["ask_variables_on_launch"]))
		{
			return;
		}

		HashSet<string> asked = new(StringComparer.Ordinal);
		if (Is(settings["survey_enabled"]))
		{
			(status, body) = await session.SendAsync(HttpMethod.Get, template + "survey_spec/", body: null, cancellationToken).ConfigureAwait(false);
			asked.UnionWith((session.Object(status, body)["spec"] as JsonArray)?.OfType<JsonObject>()
				.Select(static entry => Text(entry["variable"])).OfType<string>() ?? []);
		}

		if (!variables.All(asked.Contains))
		{
			throw AnsibleGuard.Refused($"{session.Step}: the template would ignore extra variables; it neither prompts for them nor asks them in its survey.");
		}
	}

	// The job has to be one of an allowed template. A job that is not there gives the same answer, so that ids cannot be probed.
	private async Task<(AnsibleController.Session Session, int Template, string Status)> JobAsync(
		string step, StepRunContext? context, string connection, int jobId, bool workflow, CancellationToken cancellationToken)
	{
		IList<int> templates = workflow ? options.AllowedWorkflowTemplateIds : options.AllowedJobTemplateIds;
		string refused = string.Create(CultureInfo.InvariantCulture, $"{step}: job {jobId} is not a job of an allowed template.");
		if (templates.Count == 0 || jobId <= 0)
		{
			throw AnsibleGuard.Refused(refused);
		}

		AnsibleController.Session session = await controller.OpenAsync(
			step, context?.StepName ?? step, connection, options.ApiPrefix, new AnsibleRedaction([]), cancellationToken).ConfigureAwait(false);
		(HttpStatusCode status, string body) = await session.SendAsync(
			HttpMethod.Get, Path(workflow ? WORKFLOW_JOBS : JOBS, jobId), body: null, cancellationToken).ConfigureAwait(false);
		if (status == HttpStatusCode.NotFound)
		{
			throw AnsibleGuard.Refused(refused);
		}

		JsonObject job = session.Object(status, body);
		if (Number(job[workflow ? "workflow_job_template" : "job_template"]) is not { } template || !templates.Contains(template))
		{
			throw AnsibleGuard.Refused(refused);
		}

		// Its secret variables are in its output, so they are needed to replace them
		Dictionary<string, string> hidden = await SecretsAsync(step, template, cancellationToken).ConfigureAwait(false);
		session.Hide(hidden.Values);

		return (session, template, Text(job["status"]) ?? string.Empty);
	}

	private async Task<Dictionary<string, string>> SecretsAsync(string step, int template, CancellationToken cancellationToken)
	{
		Dictionary<string, string> values = new(StringComparer.Ordinal);
		if (!options.SecretExtraVariables.TryGetValue(template, out IDictionary<string, string>? references))
		{
			return values;
		}

		try
		{
			foreach ((string variable, string reference) in references)
			{
				// The resolver reads settings of a connection, so the reference is given to it as one
				ConnectionDefinition holder = new()
				{
					Name = "ansible-options",
					Type = AnsibleController.TYPE,
					Settings = new Dictionary<string, string> { ["Value"] = reference },
				};
				values[variable] = await secrets.ReadAsync(holder, "Value", cancellationToken).ConfigureAwait(false)
					?? throw AnsibleGuard.Refused($"{step}: a secret variable could not be read.");
			}
		}
		catch (ConnectionException)
		{
			throw new StepFailureException($"{step}: a secret variable could not be read.", (FailureDetails?)null);
		}

		return values;
	}

	private static string Path(string collection, int id, string rest = "") => string.Create(CultureInfo.InvariantCulture, $"{collection}/{id}/{rest}");

	private static bool Is(JsonNode? value) => value?.GetValueKind() == JsonValueKind.True;

	private static int? Number(JsonNode? value) => value is JsonValue number && number.TryGetValue(out int result) ? result : null;

	private static string? Text(JsonNode? value) => value is JsonValue text && text.TryGetValue(out string? result) ? result : null;
}
