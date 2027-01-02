// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>What the Kubernetes steps may do. Every list is empty by default, and an empty list refuses everything it governs.</summary>
public sealed class KubernetesStepOptions
{
	/// <summary>Gets the names of the connections the steps may use.</summary>
	public IList<string> AllowedClusters { get; } = [];

	/// <summary>Gets the namespaces the steps may read and change.</summary>
	public IList<string> AllowedNamespaces { get; } = [];

	/// <summary>Gets the kinds, each as group and kind such as <c>apps/Deployment</c> or <c>core/ConfigMap</c>.</summary>
	public IList<string> AllowedKinds { get; } = [];

	/// <summary>Gets the steps that may run, by the name after <c>Kubernetes/</c>, such as <c>Get</c> or <c>Apply</c>.</summary>
	public IList<string> AllowedVerbs { get; } = [];

	/// <summary>
	/// Gets the service accounts a pod may run as with its token, each as namespace and name, such as <c>web/builder</c>. A pod whose account is not
	/// here has to be the default account with <c>automountServiceAccountToken: false</c>.
	/// </summary>
	public IList<string> AllowedServiceAccounts { get; } = [];

	/// <summary>Gets or sets a value indicating whether <c>Kubernetes/Delete</c> may delete.</summary>
	public bool AllowDelete { get; set; }

	/// <summary>Gets or sets a value indicating whether pods may be privileged or use the host, its paths, namespaces or added capabilities.</summary>
	public bool AllowPrivilegedPods { get; set; }

	/// <summary>Gets or sets a value indicating whether pod templates may refer to secrets.</summary>
	public bool AllowSecretReferences { get; set; }

	/// <summary>Gets or sets the most objects a list returns, from 1 to 5000.</summary>
	public int MaxListItems { get; set; } = 100;

	/// <summary>Gets or sets the most characters of logs a step returns, from 1 to 1048576.</summary>
	public int MaxLogLength { get; set; } = 64 * 1024;
}
