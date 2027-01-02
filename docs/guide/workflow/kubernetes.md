# Kubernetes steps

`GoldBull.Workflow.Steps.Kubernetes` reads and changes objects in a cluster and runs jobs, within limits that the host
sets. Register it with `AddKubernetesSteps`, and add `AddKubernetesWorkflows` for the two workflows.

The limits of the steps are a second line of defence. Use admission control in the cluster as well, such as Pod Security
Admission, and give the account of the connection only the rights that the workflows need.

## Connection

A connection of type `kubernetes` names exactly one source:

| Setting | Meaning |
|---|---|
| `Kubeconfig` | The text of a kubeconfig, or a secret reference to it |
| `KubeconfigPath` | The path of a kubeconfig file |
| `InCluster` | `true` to use the service account of the pod the worker runs in |
| `Context` | The context of the kubeconfig; its current context without it |

A kubeconfig can run programs on the worker through its `exec` plugins. Treat it as trusted configuration, and never
build it from workflow input.

Without `AllowedSteps` on the connection, only the Kubernetes steps can use it.

## Options

Every list of `KubernetesStepOptions` is empty by default, and an empty list refuses what it governs.

| Option | Meaning |
|---|---|
| `AllowedClusters` | Connection names |
| `AllowedNamespaces` | Namespaces |
| `AllowedKinds` | Group and kind, such as `apps/Deployment` or `core/Secret`; a bare name fails the start |
| `AllowedServiceAccounts` | Namespace and name, such as `web/builder`: the accounts a pod may run as with its token |
| `AllowedVerbs` | Step names: `Apply`, `Get`, `List`, `Delete`, `Scale`, `Restart`, `GetStatus`, `CreateJob`, `GetLogs` |
| `AllowDelete` | Needed for `Kubernetes/Delete` besides the verb; off by default |
| `AllowPrivilegedPods` | Off by default |
| `AllowSecretReferences` | Off by default |
| `MaxListItems` | 100 by default |
| `MaxLogLength` | 65536 characters by default |

## Steps

| Step | What it does |
|---|---|
| `Kubernetes/Get`, `List` | Read objects. The object itself is returned only when the request asks, because it stays in the history |
| `Kubernetes/GetStatus` | `InProgress`, `Complete` or `Failed` |
| `Kubernetes/Apply` | Server side apply without force, with the field manager `goldbull-workflow` |
| `Kubernetes/Scale`, `Restart` | Change the replicas, or the restart annotation of the pod template |
| `Kubernetes/Delete` | Deletes; an object that is not there counts as done |
| `Kubernetes/CreateJob` | Creates a job named from the key; the same key and job return the existing one, another job fails |
| `Kubernetes/GetLogs` | The logs of a pod, or of the last pod of a job |

A change is first sent as a dry run. The object the server would keep is judged, so a manifest that changes one field of
a privileged workload is refused too. The change is then sent for the version that was judged. When the object changed in
between, it is judged and sent again. An object that does not exist yet has no version: should another writer create it
in that moment, the step fails after the change, and the object stays in the cluster.

A manifest with several documents is checked and dry run as a whole before the first object is changed. It is not a
transaction: a later failure leaves the earlier objects changed. Leave `Namespace` of the request empty to apply cluster
scoped objects.

## What stays refused

- `List` kinds, and every kind that `AllowedKinds` does not name, among them `Secret`, the RBAC kinds and cluster scoped
  kinds.
- Pod templates with `privileged`, a `hostPath` volume, host network, PID or IPC, a Windows host process, added
  capabilities or an unmasked `procMount`, unless `AllowPrivilegedPods` is on.
- Pod templates with an unconfined seccomp or AppArmor profile, custom SELinux options, a sysctl outside the safe set of
  Pod Security Standards or a `hostPort`, and a `PersistentVolume` of a path on a node, unless `AllowPrivilegedPods` is on.
- Pod templates that would get a service account token, unless the account is in `AllowedServiceAccounts`.
- Pod templates that refer to a secret, unless `AllowSecretReferences` is on: a job can print a secret into its logs.

Not every setting is judged, such as `allowPrivilegeEscalation`, `hostUsers` and what a custom resource makes the
cluster do. That is what admission control is for.

## Service accounts

A pod gets a token of its service account, and a job can use it or print it into its log. So a pod template whose account
is not in `AllowedServiceAccounts` has to run as the `default` account and say `automountServiceAccountToken: false`, and
it can project no token. An ordinary workload stays usable in one of two ways:

- Add `automountServiceAccountToken: false` to its pod spec, when it does not call the API of the cluster.
- Allow its account, such as `web/default`, when it does. Give that account few rights.

This applies to the object the server would keep, so `Scale`, `Restart` and `Apply` of an existing workload need one of
the two as well.

## What to know

- A `Secret` is returned as its name, namespace and key names, never its values, also where the kind is allowed.
- Authors of a job can act as every account in `AllowedServiceAccounts`.
- Logs can hold secrets that the workload printed. `OmitOutput` keeps them out of the history.
- The manifest of a request is kept in the history, so put no secret value in it.

A refusal that another attempt cannot change, such as one of the options or of the request, is marked as not retriable.
An unexpected failure names only the step and the type of the exception.

## Workflows

`Kubernetes/RunJob` creates a job with one attempt, waits for it and returns its state, and its logs when
`IncludeLogs` is set. `Kubernetes/WaitForRollout` waits for a Deployment, StatefulSet or DaemonSet. A job or rollout
that fails gives the state `Failed`; one that passes its timeout fails the workflow and names the object.
