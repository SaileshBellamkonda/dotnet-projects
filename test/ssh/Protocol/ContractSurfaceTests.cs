// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.Ssh.Protocol;

/// <summary>
/// What the public contracts ask of an implementation: bytes, never a key object of the platform.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContractSurfaceTests
{
	[Fact]
	[Trait("Case", "TC-FEAT-032")]
	public void PublicContracts_TakeAndReturnNoPlatformKeyType()
	{
		Type[] contracts = [.. new[] { typeof(ISshAlgorithm).Assembly, typeof(SshFeatureOperations).Assembly }.SelectMany(static assembly => assembly.GetExportedTypes())];
		const BindingFlags DECLARED = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

		IEnumerable<string> offending =
			from type in contracts
			from method in type.GetMethods(DECLARED)
			from used in method.GetParameters().Select(static parameter => parameter.ParameterType).Append(method.ReturnType)
			from part in Parts(used)
			where part.Namespace?.StartsWith("System.Security.Cryptography", StringComparison.Ordinal) == true
			select $"{type.Name}.{method.Name} uses {part.Name}";

		Assert.Contains(typeof(ISshPublicKeyAlgorithm), contracts);
		Assert.Empty(offending);
	}

	// A type with the types inside it: what an array or a reference points to, and the arguments of a generic type.
	private static IEnumerable<Type> Parts(Type type) =>
		type.HasElementType ? Parts(type.GetElementType()!) : type.GetGenericArguments().SelectMany(Parts).Prepend(type);
}
