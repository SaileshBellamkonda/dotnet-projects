// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines the automation tools supported for workflow orchestration and execution in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// This enumeration specifies the available automation backends that can be used to execute automation rules, orchestrate workflows, and perform remediation actions. Each tool has specific capabilities and integration requirements.
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
/// <item>Selecting automation backend for workflow orchestration and execution</item>
/// <item>Configuring automation rule tool preferences and capabilities</item>
/// <item>Integrating with external automation platforms and engines</item>
/// <item>Enabling plug-in based automation architecture</item>
/// </list>
/// </para>
/// <para>
/// <b>Serialization:</b> Values are serialized as strings for JSON and database storage compatibility, ensuring cross-platform interoperability and version stability.
/// </para>
/// </remarks>
/// <seealso href="https://www.ansible.com/">Ansible Documentation</seealso>
public enum AutomationTool
{
	/// <summary>
	/// The first-party workflow engine for reliable, stateful workflow execution.
	/// </summary>
	/// <remarks>
	/// Provides long-running, stateful workflow execution with automatic retry, compensation, and state management. Ideal for complex multi-step workflows requiring reliability and observability.
	/// </remarks>
	Workflow,

	/// <summary>
	/// Ansible for agentless configuration management and automation.
	/// </summary>
	/// <remarks>
	/// Enables infrastructure automation, configuration management, and application deployment using YAML playbooks. Suitable for server provisioning and configuration tasks.
	/// </remarks>
	Ansible
}
