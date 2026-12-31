# Running Terraform and OpenTofu from a workflow

> **Scope**: the `Terraform/Plan`, `Terraform/Apply` and `Terraform/Output` steps of `GoldBull.Workflow.Steps.Terraform`,
> which plan a configured workspace, apply exactly the plan that was approved and read its outputs.

## 1. Before you use it

> [!WARNING]
> A configuration is code. Its directory, the providers it loads and provisioners such as `local-exec` run with the
> rights of the worker. Run these steps on a dedicated worker with a narrow identity, and let only reviewed changes reach
> the configuration directories.

- The operator installs `terraform` or `tofu`. The package brings neither.
- A saved plan file holds secrets. It stays in `PlanDirectory` until it is applied or older than `PlanRetention`.
- State files and backends are not handled by these steps. The configuration says where the state is, and protecting it
  is up to you.
- Every variable a request passes is kept in the workflow history and is visible there. Pass secrets as secret variables
  of the workspace.
- Plan and apply need the same worker, or a `PlanDirectory` that the workers share. A shared folder must be at the same
  path, and the configuration directories too.
- No step retries on its own. Do not add a retry to `Apply`: a plan that an apply started with is deleted, and the state
  may have changed.

## 2. Set up

```bash
dotnet add package GoldBull.Workflow.Steps.Terraform
```

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<TerraformStepOptions>(options =>
{
    options.BinaryPath = "/usr/bin/tofu";
    options.WorkspaceRoot = "/opt/workflow/infrastructure";
    options.PlanDirectory = "/var/lib/workflow/plans";
    options.AllowApply = true;

    TerraformWorkspaceOptions network = new() { Directory = "network" };
    network.SecretVariables["api_token"] = "secret:env:NETWORK_API_TOKEN";
    options.Workspaces["network"] = network;

    options.InheritedEnvironment.Add("PATH");
    options.InheritedEnvironment.Add("HOME");
});
builder.Services.AddWorkflowWorker(worker => worker.AddTerraformSteps());
```

`AddTerraformSteps` takes an optional key. With `AddTerraformSteps("prod")` the options have the name `prod`, the steps
run as `prod/Terraform/Plan` and so on, and a workflow calls `context.CreateClient<ITerraformSteps>("prod")`.

## 3. Configure workspaces

A request names a workspace, never a directory or a program. A refused request starts no process.

| `TerraformStepOptions` | Default | Meaning |
|---|---|---|
| `BinaryPath` | none | The `terraform` or `tofu` program, as an absolute path |
| `WorkspaceRoot` | none | The absolute folder that holds the configuration directories |
| `Workspaces` | empty | The workspaces by name: the directory below the root and the secret variables |
| `PlanDirectory` | none | The absolute folder of the saved plans, for the account of the worker only |
| `AllowApply` | `false` | Whether `Apply` may run |
| `AllowDestroy` | `false` | Whether a plan may remove resources, replacements included |
| `PlanRetention` | 24 hours | How long a saved plan can be applied |
| `ApplyStopGracePeriod` | 5 minutes | How long an apply that has to end is given to stop before it is killed |
| `InheritedEnvironment` | empty | The environment variables of the worker that the program gets |
| `Timeout` | 30 minutes | How long one command may run |
| `MaxPlanJsonBytes` | 16 MiB | The most JSON of a plan or of the outputs that is read; more is refused |
| `MaxOutputLength` | 65536 | The most characters of addresses, apply output or outputs that are returned |

A secret variable is a `secret:{scheme}:{reference}` value, resolved as in [connections](connections.md). Its name is a
Terraform identifier. A request that passes a variable of that name is refused.

The program gets the variables named in `InheritedEnvironment`, `TF_IN_AUTOMATION=1` and `TF_INPUT=0`, and nothing else.
A provider that reads credentials from the environment needs their names in the list.

The `PlanDirectory` is created for the account of the worker only. On Unix, a folder that already exists and that other
accounts can reach, or that another account owns, is refused. A worker that runs as `root` passes the owner check for
any folder, and Windows has no owner check: the folder's access list is replaced, so give the worker a folder of its own.

Give registrations that share a `PlanDirectory` different keys. Two hosts that use the same key, workspace and paths are
taken for the same one, whatever their `AllowApply` says: give each environment a `PlanDirectory` of its own.

## 4. Plan, approve, apply

```csharp
ITerraformSteps terraform = context.CreateClient<ITerraformSteps>();

TerraformPlanResultV1 plan = await terraform.PlanV1Async(new TerraformPlanRequestV1("network"));
if (!plan.HasChanges)
{
    return;
}

ApprovalResult approval = await context.RequestApproval(
    "infrastructure-approvers",
    $"Apply plan {plan.PlanSha256}: {plan.Add} to add, {plan.Change} to change, {plan.Destroy} to destroy",
    TimeSpan.FromDays(1));

if (approval.Decision == ApprovalDecision.Approve)
{
    await terraform.ApplyV1Async(new TerraformApplyRequestV1("network", plan.PlanId, plan.PlanSha256));
}
```

`Plan` runs `init` and `plan`, saves the plan and returns the counts, the resource addresses with their actions, the plan
identifier and the SHA-256 of the file. No value of a resource is returned. A replacement counts as one added and one
destroyed resource.

`Apply` takes the identifier and the hash. It refuses a plan that is missing, older than `PlanRetention`, saved for
another workspace, registration or workflow instance, or whose hash differs, and it applies each plan once. So `Plan` and
`Apply` belong in one workflow: a sub-workflow is another instance. A later run that reuses the instance id counts as the
same instance, so take `PlanId` and `PlanSha256` from the `Plan` step of the run, not from its input. While `AllowDestroy` is `false` it reads the
saved plan itself and refuses one that removes anything.

The result of `Apply` is the end of what the program wrote. `Output` returns the outputs that are not marked as
sensitive; those that are sensitive are left out.

The secret variables of the workspace are replaced by `[redacted]` in addresses, apply output and outputs. A value that
the configuration transforms, such as an encoded or a cut copy, is not recognised.
Each secret is looked for as given, trimmed, with LF and with CRLF line ends, as a JSON text writes it, and line by
line for lines of eight characters or more.

A refusal that another attempt cannot change, such as one of the options or of the request, is marked as not retriable.
An unexpected failure names only the step and the type of the exception.

A failure names the command and its exit code and holds no text of the program, because that text can carry values. To
see why a command failed, run it in the configuration directory on the worker.

## 5. Stopping

An `Apply` that passes `Timeout`, or that is cancelled, is asked to stop and killed after `ApplyStopGracePeriod`. A
killed apply can leave the state locked and incomplete. After a timeout the failure says so. A cancelled apply reports the
cancellation only, and the worker logs a warning that the state may be locked: check the state before you plan again.

Set the shutdown timeout of the host above `ApplyStopGracePeriod`, or a shutdown ends the worker while the program still
stops:

```csharp
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromMinutes(6));
```

On Windows, a worker without a console, such as a service, cannot ask the program to stop: the apply is killed at once.
