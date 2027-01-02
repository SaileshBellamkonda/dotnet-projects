# GoldBull.Workflow.Steps.Ansible

Workflow steps that launch job and workflow job templates of an Ansible automation controller or AWX, read and cancel
their jobs and read the end of their output, and a workflow that launches once and waits on durable timers.

Everything is refused until the host allows it: the templates, the extra variables and the host limits. A launch is not
safe to repeat, so no step sends one twice.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Ansible
```

## Usage

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<AnsibleStepOptions>(options =>
{
    options.AllowedJobTemplateIds.Add(7);
    options.AllowedLimits.Add("web");
    options.AllowedExtraVariables.Add("version");
});
builder.Services.AddWorkflowWorker(worker => worker.AddAnsibleSteps().AddAnsibleWorkflows());
```

The guide page [Ansible steps](https://saileshbellamkonda.github.io/dotnet-projects/workflow/ansible.html) has the
connection settings, the rules of a launch and what the history holds.
