// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients;

/// <summary>
/// Converts or maps Berth collection configurations to official Docker configurations.
/// </summary>
/// <typeparam name="TSource">Testcontainer configuration type.</typeparam>
/// <typeparam name="TTarget">Official Docker configuration type.</typeparam>
/// <remarks>
/// Initializes a new instance of the <see cref="CollectionConverter{TSource,TTarget}" /> class.
/// </remarks>
/// <param name="name">Name of the converter.</param>
internal abstract class CollectionConverter<TSource, TTarget>(string name) : BaseConverter<IEnumerable<TSource>, IEnumerable<TTarget>>(name)
{
}
