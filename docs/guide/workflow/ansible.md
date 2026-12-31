# Ansible steps

`GoldBull.Workflow.Steps.Ansible` calls the REST API of an Ansible automation controller or AWX. Register it with
`AddAnsibleSteps`, and add `AddAnsibleWorkflows` for the workflow `Ansible/RunJob`.

## Connection

A connection of type `ansible` is an HTTP connection to the controller:

```json
"Connections": {
  "controller": {
    "Type": "ansible",
    "BaseAddress": "https://controller.example.com/",
    "Auth": { "Kind": "Bearer", "Token": "secret:env:CONTROLLER_TOKEN" },
    "Limits": { "AllowedPathPrefixes": [ "api/controller/v2/" ] }
  }
}
```

Sign in with a token, since no cookies are kept. Give the token's user only the rights to the templates that the
workflows launch, and limit the connection to the methods and paths it needs.

Without `AllowedSteps`, only the Ansible steps can use the connection. Do not add `Http/Send` to it: that step knows
none of the allow lists below.

## Options

| Option | Meaning |
|---|---|
| `ApiPrefix` | `api/controller/v2/`, the path behind a platform gateway; `api/v2/` for AWX |
| `AllowedJobTemplateIds` | Job templates that may be launched and whose jobs may be read and cancelled |
| `AllowedWorkflowTemplateIds` | The same for workflow job templates |
| `AllowedExtraVariables` | Names of the extra variables a request may pass |
| `SecretExtraVariables` | Per template id, variables that the host adds from `secret:` references |
| `AllowedLimits` | Host limits, compared as written |
| `TemplatesWithoutLimit` | Template ids that may be launched without a limit |
| `MaxOutputLength` | 65536 characters by default |

Every list is empty by default, and an empty list refuses what it governs. `AllowedExtraVariables` is one list for all
templates. A variable such as `ansible_ssh_common_args` changes how Ansible connects, so list only names whose every
value you would accept from a workflow author.

## Launch rules

- A launch needs a limit from `AllowedLimits`, except for a template in `TemplatesWithoutLimit`. An empty `AllowedLimits`
  therefore refuses every other launch.
- The step first reads the launch settings of the template. The controller drops a limit or a variable that the template
  does not prompt for and launches all the same, so such a launch is refused. Variables of a survey count as asked.
- When the controller still reports ignored fields, the step cancels the job and fails. The playbook may have started.
- A launch is sent once. When its answer is lost or is an error, the step fails for good: whether a job started is then
  not known, so look at the controller before you run it again.
- A sliced job template is refused: it starts a workflow job, which the job steps do not read. Launch it through a
  workflow job template instead. Should one be sliced only between the check and the launch, the step cancels the run
  and fails.

## Jobs and output

`Ansible/GetJob`, `CancelJob` and `GetJobOutput` work only on jobs of an allowed template. A job of another template and
a job that does not exist give the same failure. Cancelling a job that has ended counts as done.

`GetJobOutput` returns the end of the output of a job and marks a cut; `OmitOutput` leaves it out. Workflow jobs have
no output of their own.

A connection reads answers of 1 MiB unless its `MaxResponseBytes` says otherwise. A longer output is left out of the
result, which then has `Truncated` and `OutputTooLarge` set; the job state is not affected.

A refusal that another attempt cannot change, such as one of the options or of the request, is marked as not retriable.
An unexpected failure names only the step and the type of the exception.

## The workflow

`Ansible/RunJob` launches once, waits on durable timers, 1 hour unless `Timeout` says otherwise, and returns the job id.
A job that ends as failed, error or canceled fails the workflow with its id. The output is returned only with
`IncludeOutput`.

## What the history holds

- The limit and the extra variables of a request are kept as they are. Put no secret in them; use
  `SecretExtraVariables`, whose values the history does not hold.
- Output is kept when a step or the workflow returns it. The token and the secret variables are replaced with
  `[redacted]`, also each line of a secret of several lines; other secrets that a playbook prints are not: use `no_log` in the playbook.
- A secret that a playbook changes, such as by encoding it, is not found in the output.
