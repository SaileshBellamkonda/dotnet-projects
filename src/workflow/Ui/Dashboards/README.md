# GoldBull.Workflow.Ui.Dashboards

The workflow data source of the dashboards. It offers instance counts by status, the trend of created and finished
instances, the instance list, the recent runs of one workflow and the workers, each only where the hub has the feature and
the user has the permission. Every read goes through the workflow API with the signed-in user's credential.

```csharp
services.AddWorkflowUi(configuration);
services.AddWorkflowDashboards();
```

## Install

```bash
dotnet add package GoldBull.Workflow.Ui.Dashboards
```
