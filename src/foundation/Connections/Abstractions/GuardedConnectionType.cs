// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>
/// States that a connection type belongs to a step library with its own allow lists, so that other steps need to be named by the connection.
/// </summary>
/// <remarks>
/// <para>
/// A step library registers one as a singleton for each of its connection types. The source of definitions puts the prefixes into
/// <see cref="ConnectionDefinition.OwnerStepPrefixes"/> of every definition of the type, compared without case.
/// </para>
/// </remarks>
public sealed record GuardedConnectionType
{
	/// <summary>Initializes a new instance of the <see cref="GuardedConnectionType"/> class.</summary>
	/// <param name="type">The guarded connection type.</param>
	/// <param name="ownerStepPrefixes">The prefixes of the step names of the owning library, each with the service key the library was added under.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public GuardedConnectionType(string type, IReadOnlyList<string> ownerStepPrefixes)
	{
		ArgumentNullException.ThrowIfNull(type);
		ArgumentNullException.ThrowIfNull(ownerStepPrefixes);

		Type = type;
		OwnerStepPrefixes = Array.AsReadOnly<string>([.. ownerStepPrefixes]);
	}

	/// <summary>Gets the guarded connection type.</summary>
	public string Type { get; }

	/// <summary>Gets the prefixes of the step names that own the type.</summary>
	public IReadOnlyList<string> OwnerStepPrefixes { get; }
}
