// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The kinds of work that a package contributes to an engine, and so the kinds that <see cref="Contributions"/> keeps apart: a step and a workflow of one name live in different catalogs of the engine and do not clash.
/// </summary>
/// <remarks>
/// <para>
/// A step and a workflow belong to the workflow engine, an activity and an orchestration to the durable task engine. NetTiller.Core knows no engine: the kind only says which name rules and which ledgers apply. A step and an activity are
/// registered under the name of their service key, so their final name is prefixed with the key (<see cref="ContributedNames.FinalName"/>) and their calls are metered under an operation derived from the name
/// (<see cref="ContributedNames.OperationFor"/>); a workflow and an orchestration carry no prefix and no operation.
/// </para>
/// <para>
/// The members are only added to, and the order does not change.
/// </para>
/// </remarks>
public enum ContributionKind
{
	/// <summary>A step of a workflow: a method that a workflow calls by name and version, registered under the service key of its credential domain.</summary>
	Step = 0,

	/// <summary>A workflow: a class that the workflow engine runs by name and version, registered without a prefix.</summary>
	Workflow = 1,

	/// <summary>An activity of a durable task orchestration: a method that an orchestration calls by name and version, registered under the service key of its credential domain.</summary>
	Activity = 2,

	/// <summary>A durable task orchestration: a class that the durable task engine runs by name and version, registered without a prefix.</summary>
	Orchestration = 3,
}
