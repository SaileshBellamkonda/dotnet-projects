# GoldBull.Workflow.Definitions.Abstractions

The document model of workflow definitions, which are workflows written as data instead of code, with the publisher
interface and its options.

## Install

```bash
dotnet add package GoldBull.Workflow.Definitions.Abstractions
```

## Contents

- `DefinitionDocument` and one record for each node kind.
- `IWorkflowDefinitionPublisher`, which validates, publishes and retires definitions, and `DefinitionProblem`, which
  says what is wrong with one.
- `WorkflowDefinitionOptions`, the allow lists and step limits of a host. All are empty by default.

The store interfaces for published definitions are in `GoldBull.Workflow.Abstractions`.
