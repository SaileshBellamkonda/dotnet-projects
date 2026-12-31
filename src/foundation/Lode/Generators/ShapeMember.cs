// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Generators;

/// <summary>
/// One bound member.
/// </summary>
internal sealed class ShapeMember(IPropertySymbol property, IParameterSymbol? parameter, bool hasDefault)
{
	public IPropertySymbol Property { get; } = property;

	public IParameterSymbol? Parameter { get; } = parameter;

	public bool HasDefault { get; } = hasDefault;

	public string Key { get; } = CamelCase(property.Name);

	public bool IsNullable => Property.NullableAnnotation == NullableAnnotation.Annotated
		|| Property.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

	// The rule of the camel-case naming of JSON: the leading run of capitals goes to lower case, but for the last of it
	// when a lower-case letter follows.
	private static string CamelCase(string name)
	{
		char[] characters = name.ToCharArray();
		for (int index = 0; index < characters.Length; index++)
		{
			if (index == 1 && !char.IsUpper(characters[index]))
			{
				break;
			}

			if (index > 0 && index + 1 < characters.Length && !char.IsUpper(characters[index + 1]))
			{
				break;
			}

			characters[index] = char.ToLowerInvariant(characters[index]);
		}

		return new string(characters);
	}
}
