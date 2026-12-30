// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>What the Ansible steps may do. Every list is empty by default, and an empty list refuses what it governs.</summary>
public sealed class AnsibleStepOptions
{
	/// <summary>Gets or sets the path of the controller API below the base address of the connection; AWX answers below <c>api/v2/</c>.</summary>
	public string ApiPrefix { get; set; } = "api/controller/v2/";

	/// <summary>Gets the ids of the job templates that may be launched, and whose jobs may be read and cancelled.</summary>
	public IList<int> AllowedJobTemplateIds { get; } = [];

	/// <summary>Gets the ids of the workflow job templates that may be launched, and whose jobs may be read and cancelled.</summary>
	public IList<int> AllowedWorkflowTemplateIds { get; } = [];

	/// <summary>Gets the names of the extra variables a request may pass.</summary>
	public IList<string> AllowedExtraVariables { get; } = [];

	/// <summary>Gets, per template id, the extra variables the host adds: the name and a <c>secret:</c> reference to the value. A request cannot pass these.</summary>
	public IDictionary<int, IDictionary<string, string>> SecretExtraVariables { get; } = new Dictionary<int, IDictionary<string, string>>();

	/// <summary>Gets the host limits a launch may use, compared as they are written.</summary>
	public IList<string> AllowedLimits { get; } = [];

	/// <summary>Gets the ids of the templates that may be launched without a limit.</summary>
	public IList<int> TemplatesWithoutLimit { get; } = [];

	/// <summary>Gets or sets the most characters of output a step returns, from 1 to 1048576.</summary>
	public int MaxOutputLength { get; set; } = 64 * 1024;
}
