// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Generators;

/// <summary>
/// How a collection or dictionary type is bound.
/// </summary>
/// <param name="Method">The factory of <c>LodeMetadata</c>.</param>
/// <param name="Element">The type of the elements, or of the values of a dictionary.</param>
/// <param name="Create">The expression that makes the collection from <c>items</c>.</param>
/// <param name="Key">The type of the keys of a dictionary whose keys are no strings.</param>
internal sealed record CollectionShape(string Method, ITypeSymbol Element, string Create, ITypeSymbol? Key);
