# GoldBull.Workflow.Steps.Webhook

The `Webhook/Send` workflow step, which posts a signed JSON payload through a named `http` connection.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Webhook
```

## Usage

```csharp
using GoldBull.Workflow.Steps.Webhook;

builder.Services.AddWorkflowWorker(worker => worker.AddWebhookSteps());
```

The host also registers the connection services with `AddConnections`; it fails at start without them.
