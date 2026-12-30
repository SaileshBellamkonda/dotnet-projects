# GoldBull.Workflow.Steps.Kubernetes

Workflow steps that read, apply, scale, restart and delete Kubernetes objects, run jobs and read their logs, and two
workflows that wait for a job or a rollout on durable timers. Built on the official C# client.

Everything is refused until the host allows it: the clusters, the namespaces, the kinds, the steps and the service
accounts. A pod template takes no account token unless its account is allowed, so it says
`automountServiceAccountToken: false` otherwise.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Kubernetes
```

## Usage

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<KubernetesStepOptions>(options =>
{
    options.AllowedClusters.Add("production");
    options.AllowedNamespaces.Add("web");
    options.AllowedKinds.Add("apps/Deployment");
    options.AllowedVerbs.Add("Apply");
    options.AllowedVerbs.Add("GetStatus");
});
builder.Services.AddWorkflowWorker(worker => worker.AddKubernetesSteps().AddKubernetesWorkflows());
```

The guide page [Kubernetes steps](https://saileshbellamkonda.github.io/dotnet-projects/workflow/kubernetes.html)
has the connection settings, the steps and what stays refused.
