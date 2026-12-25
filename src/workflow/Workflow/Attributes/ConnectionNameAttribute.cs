// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Attributes;

/// <summary>
/// Marks a property or parameter of a step or workflow input as the name of a connection.
/// </summary>
/// <param name="connectionType">
/// The type of connection the member takes, such as <c>http</c>, or <c>*</c> for any type.
/// </param>
/// <remarks>
/// The mark is for the published schema, so that a reader of the catalogue knows to offer a connection here. It
/// does not check the value and grants no access to a connection.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class ConnectionNameAttribute(string connectionType = "*") : Attribute
{
	/// <summary>Gets the type of connection the member takes, or <c>*</c> for any type.</summary>
	public string ConnectionType { get; } = connectionType;
}
