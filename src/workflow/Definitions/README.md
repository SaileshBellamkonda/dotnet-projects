# GoldBull.Workflow.Definitions

Workflow definitions: workflows written as JSON documents that are validated and published to a task hub, without
building or deploying code.

## Install

```bash
dotnet add package GoldBull.Workflow.Definitions
```

## Good to know

- A definition is untrusted input. A document may be at most 256 KiB, hold at most 500 nodes and nest them at most 16
  deep.
- Publishing is a privileged action: a definition can use only what the allow lists of the host admit, and they are
  empty by default.
